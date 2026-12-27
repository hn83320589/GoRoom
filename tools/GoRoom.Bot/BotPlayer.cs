using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using GoRoom.Contracts;
using GoRoom.Engine;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace GoRoom.Bot;

/// <summary>一個機器人：真實登入、真實 SignalR 連線，並會隨機斷線重連。</summary>
public sealed class BotPlayer(BotOptions options, string userName, string password, Random random, BotStats stats)
    : IAsyncDisposable
{
    private readonly Lock _lock = new();
    private readonly CookieContainer _cookies = new();
    private readonly TaskCompletionSource<Guid> _gameStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<InviteDto> _invited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _wake = new(0);
    private readonly Queue<GameEvent> _events = [];
    private HubConnection? _connection;
    private Guid _gameId;

    // 以下狀態只由對局迴圈存取。
    private LocalGame _local = null!;
    private GameStateDto _state = null!;
    private Stone _you;
    private long _revision;
    private long _confirmedMarks = -1;

    public int UserId { get; private set; }

    public string UserName => userName;

    public async Task LoginAsync(CancellationToken cancellation)
    {
        using var handler = new HttpClientHandler { CookieContainer = _cookies };
        using var http = new HttpClient(handler) { BaseAddress = options.Url };
        var response = await http.PostAsJsonAsync("/api/auth/login", new LoginRequest(userName, password), cancellation);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"{userName} 登入失敗（{(int)response.StatusCode}）。伺服器是否以 Seed:Bots 建立了機器人帳號？");
        }

        UserId = (await response.Content.ReadFromJsonAsync<PlayerDto>(GoRoomJson.CreateOptions(), cancellation))!.Id;
        await ConnectAsync(cancellation);
    }

    public async Task InviteAsync(BotPlayer opponent, CancellationToken cancellation)
    {
        var invite = new InviteOptions(options.BoardSize, 0, new TimeSettingsDto(3600, 3, 30), ColorChoice.Random);
        Ensure(await _connection!.InvokeAsync<CommandResult>("SendInvite", opponent.UserId, invite, cancellation));
    }

    public async Task AcceptAsync(CancellationToken cancellation)
    {
        var invite = await _invited.Task.WaitAsync(cancellation);
        Ensure(await _connection!.InvokeAsync<CommandResult>("RespondInvite", invite.Id, true, cancellation));
    }

    /// <summary>下完一盤，回傳與伺服器最終盤面的差異；一致時為 null。</summary>
    public async Task<string?> PlayGameAsync(CancellationToken cancellation)
    {
        _gameId = await _gameStarted.Task.WaitAsync(cancellation);
        await JoinAsync(cancellation);

        while (_state.Phase != MatchPhase.Finished)
        {
            if (_state.Phase == MatchPhase.Playing && _state.ToPlay == _you)
            {
                await TakeTurnAsync(cancellation);
            }
            else if (_state.Phase == MatchPhase.Scoring && _confirmedMarks != _state.MarksVersion)
            {
                _confirmedMarks = _state.MarksVersion;
                await SendReliablyAsync("ConfirmScore", [_gameId, Guid.NewGuid(), _confirmedMarks], cancellation);
            }
            else
            {
                await _wake.WaitAsync(cancellation);
            }

            await ApplyEventsAsync(cancellation);
        }

        if (_state.Result!.Reason != EndReason.Score)
        {
            stats.AddError($"{userName}：對局以 {_state.Result.Reason} 結束，而不是正常計分。");
        }

        // 本地盤面來自沿途收到的事件；另外取得一份伺服器的最終狀態來比對。
        var final = await _connection!.InvokeAsync<JoinResult>("JoinGame", _gameId, cancellation);
        return _local.Compare(final.Snapshot!);
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _wake.Dispose();
    }

    private async Task TakeTurnAsync(CancellationToken cancellation)
    {
        if (options.ThinkMs > 0)
        {
            await Task.Delay(random.Next(options.ThinkMs + 1), cancellation);
        }

        var point = _local.ChooseMove(random);
        var requestId = Guid.NewGuid();
        var (method, arguments) = point is { } chosen
            ? ("Play", new object?[] { _gameId, requestId, _state.TurnId, chosen })
            : ("Pass", [_gameId, requestId, _state.TurnId]);
        var turn = _state.TurnId;

        if (random.NextDouble() < options.DropRate)
        {
            // 一半在送出前斷線，一半在送出後、收到回應前斷線，後者必須以相同編號重送。
            if (random.Next(2) == 0)
            {
                stats.MarkSent(_gameId, _local.MoveCount + 1);
                stats.AddResend();
                await _connection!.SendCoreAsync(method, arguments, cancellation);
            }

            await ReconnectAsync(cancellation);
        }

        stats.MarkSent(_gameId, _local.MoveCount + 1);
        await SendReliablyAsync(method, arguments, cancellation);

        // 等到自己也收到這一手的推送，才以新的盤面思考下一手。
        while (_state.TurnId <= turn && _state.Phase == MatchPhase.Playing)
        {
            if (!await ApplyEventsAsync(cancellation))
            {
                await _wake.WaitAsync(cancellation);
            }
        }
    }

    private async Task SendReliablyAsync(string method, object?[] arguments, CancellationToken cancellation)
    {
        while (true)
        {
            try
            {
                var startedAt = Stopwatch.GetTimestamp();
                var result = await _connection!.InvokeCoreAsync<CommandResult>(method, arguments, cancellation);
                if (method is "Play" or "Pass")
                {
                    stats.MarkAcknowledged(startedAt);
                }

                Ensure(result);
                return;
            }
            catch (Exception exception) when (exception is not InvalidOperationException && !cancellation.IsCancellationRequested)
            {
                stats.AddError($"{userName}：{method} 連線中斷：{exception.Message}");
                await ReconnectAsync(cancellation);
            }
        }
    }

    private async Task ReconnectAsync(CancellationToken cancellation)
    {
        stats.AddReconnect();
        await _connection!.DisposeAsync();
        await ConnectAsync(cancellation);
        await JoinAsync(cancellation);
    }

    private async Task ConnectAsync(CancellationToken cancellation)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(options.Url, HubRoutes.Go), http => http.Cookies = _cookies)
            .AddJsonProtocol(json => GoRoomJson.Configure(json.PayloadSerializerOptions))
            .Build();
        connection.On<Guid>(nameof(IGoClient.GameStarted), id => _gameStarted.TrySetResult(id));
        connection.On<IReadOnlyList<InviteDto>>(nameof(IGoClient.InvitesChanged), invites =>
        {
            if (invites.FirstOrDefault(invite => invite.To.Id == UserId) is { } invite)
            {
                _invited.TrySetResult(invite);
            }
        });
        connection.On<GameEvent>(nameof(IGoClient.GameChanged), Receive);
        await connection.StartAsync(cancellation);
        await connection.InvokeAsync<SessionDto>("GetSession", cancellation);
        _connection = connection;
    }

    private void Receive(GameEvent change)
    {
        if (change.Move is { } move && move.Color != _you)
        {
            stats.MarkDelivered(change.GameId, move.Number);
        }

        lock (_lock)
        {
            _events.Enqueue(change);
        }

        _wake.Release();
    }

    private async Task JoinAsync(CancellationToken cancellation)
    {
        var joined = await _connection!.InvokeAsync<JoinResult>("JoinGame", _gameId, cancellation);
        Ensure(joined.Result);
        var snapshot = joined.Snapshot!;
        _you = snapshot.You;
        _local = new LocalGame(snapshot.Info);
        _local.Rebuild(snapshot.Moves);
        _state = snapshot.State;
        _revision = snapshot.Revision;
    }

    private async Task<bool> ApplyEventsAsync(CancellationToken cancellation)
    {
        var applied = false;
        while (true)
        {
            GameEvent? change;
            lock (_lock)
            {
                if (!_events.TryDequeue(out change))
                {
                    return applied;
                }
            }

            if (change.Revision <= _revision)
            {
                continue;
            }

            applied = true;
            if (change.Revision != _revision + 1)
            {
                stats.AddError($"{userName}：事件版本由 {_revision} 跳到 {change.Revision}。");
                await JoinAsync(cancellation);
                continue;
            }

            if (change.Move is not null)
            {
                _local.Apply(change.Move);
            }

            _state = change.State;
            _revision = change.Revision;
        }
    }

    private void Ensure(CommandResult result)
    {
        if (!result.Ok)
        {
            throw new InvalidOperationException($"{userName}：操作被拒絕：{result.Code} {result.Message}");
        }
    }
}
