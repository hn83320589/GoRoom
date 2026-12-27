using System.Net.Http.Json;
using GoRoom.Contracts;
using GoRoom.Engine;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace GoRoom.Server.Tests.Support;

/// <summary>以真實 SignalR 連線操作的使用者，會像前端一樣依事件維護對局狀態。</summary>
public sealed class GoClient : IAsyncDisposable
{
    // 只用來避免測試卡死，正常情況下事件會立即抵達。
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly Lock _lock = new();
    private readonly HubConnection _connection;
    private readonly List<object> _received = [];
    private readonly List<MoveDto> _moves = [];
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private GoClient(int userId, HubConnection connection)
    {
        UserId = userId;
        _connection = connection;
        connection.On<GameEvent>(nameof(IGoClient.GameChanged), change => Record(change));
        connection.On<UndoNotice>(nameof(IGoClient.UndoChanged), notice => Record(notice));
        connection.On<Guid>(nameof(IGoClient.GameStarted), gameId => Record(new Started(gameId)));
        connection.On<InviteClosed>(nameof(IGoClient.InviteClosed), closed => Record(closed));
        connection.On<IReadOnlyList<InviteDto>>(nameof(IGoClient.InvitesChanged), invites => Record(new Invites(invites)));
        connection.On<LobbySnapshot>(nameof(IGoClient.LobbyChanged), lobby => Record(lobby));
    }

    public int UserId { get; }

    public GameStateDto State { get; private set; } = null!;

    public long Revision { get; private set; }

    /// <summary>收到的事件版本不連續，代表漏了事件。</summary>
    public bool SawGap { get; private set; }

    public IReadOnlyList<MoveDto> Moves
    {
        get
        {
            lock (_lock)
            {
                return [.. _moves];
            }
        }
    }

    public static async Task<GoClient> ConnectAsync(WebApplicationFactory<Program> factory, string userName)
    {
        var http = factory.CreateClient();
        var login = await http.LoginAsync(userName);
        login.EnsureSuccessStatusCode();
        var me = await login.Content.ReadFromJsonAsync<PlayerDto>(GoRoomJson.CreateOptions());
        var cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, HubRoutes.Go), options =>
            {
                options.Headers.Add("Cookie", cookie);
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.WebSocketFactory = async (context, cancellation) =>
                {
                    var sockets = factory.Server.CreateWebSocketClient();
                    sockets.ConfigureRequest = request => request.Headers.Cookie = cookie;
                    return await sockets.ConnectAsync(context.Uri, cancellation);
                };
            })
            .AddJsonProtocol(options => GoRoomJson.Configure(options.PayloadSerializerOptions))
            .Build();
        var client = new GoClient(me!.Id, connection);
        await connection.StartAsync();

        // StartAsync 在交握後就返回；第一個呼叫會等到伺服器處理完上線，之後才算真正在線。
        await client.InvokeAsync<SessionDto>("GetSession");
        return client;
    }

    public Task<T> InvokeAsync<T>(string method, params object?[] arguments) =>
        _connection.InvokeCoreAsync<T>(method, arguments);

    public Task<CommandResult> SendAsync(string method, params object?[] arguments) =>
        InvokeAsync<CommandResult>(method, arguments);

    public async Task OkAsync(string method, params object?[] arguments)
    {
        var result = await SendAsync(method, arguments);
        Assert.True(result.Ok, $"{method} 被拒絕：{result.Code} {result.Message}");
    }

    public async Task FailAsync(string code, string method, params object?[] arguments)
    {
        var result = await SendAsync(method, arguments);
        Assert.False(result.Ok, $"{method} 應該被拒絕");
        Assert.Equal(code, result.Code);
        Assert.NotEmpty(result.Message!);
    }

    public async Task<GameSnapshot> JoinAsync(Guid gameId)
    {
        var joined = await InvokeAsync<JoinResult>("JoinGame", gameId);
        Assert.True(joined.Result.Ok, joined.Result.Message);
        var snapshot = joined.Snapshot!;
        lock (_lock)
        {
            _moves.Clear();
            _moves.AddRange(snapshot.Moves);
            State = snapshot.State;
            Revision = snapshot.Revision;
            foreach (var change in _received.OfType<GameEvent>().Where(e => e.GameId == gameId).ToList())
            {
                Apply(change);
            }
        }

        return snapshot;
    }

    /// <summary>以目前看到的輪次落子，並等到自己也收到推送。</summary>
    public async Task PlayAsync(Guid gameId, int point)
    {
        var turn = State.TurnId;
        await OkAsync("Play", gameId, Guid.NewGuid(), turn, point);
        await WaitUntilAsync(() => State.TurnId > turn);
    }

    public async Task PassAsync(Guid gameId)
    {
        var turn = State.TurnId;
        await OkAsync("Pass", gameId, Guid.NewGuid(), turn);
        await WaitUntilAsync(() => State.TurnId > turn);
    }

    public Task SyncWithAsync(GoClient other) => WaitUntilAsync(() => Revision >= other.Revision);

    public async Task<GameStateDto> WaitForStateAsync(Func<GameStateDto, bool> condition)
    {
        await WaitUntilAsync(() => condition(State));
        return State;
    }

    public async Task<ResultDto> WaitForResultAsync() =>
        (await WaitForStateAsync(state => state.Result is not null)).Result!;

    public async Task<Guid> WaitForGameStartedAsync()
    {
        await WaitUntilAsync(() => _received.OfType<Started>().Any());
        lock (_lock)
        {
            var started = _received.OfType<Started>().Last();
            _received.RemoveAll(message => message is Started);
            return started.GameId;
        }
    }

    public async Task<InviteDto> WaitForInviteAsync(int fromUserId)
    {
        InviteDto? found = null;
        await WaitUntilAsync(() => (found = LatestInvites().SingleOrDefault(i => i.From.Id == fromUserId)) is not null);
        return found!;
    }

    public Task WaitForNoInvitesAsync() =>
        WaitUntilAsync(() => _received.OfType<Invites>().Any() && LatestInvites().Count == 0);

    public async Task<T> WaitForAsync<T>(Func<T, bool>? condition = null)
    {
        T? found = default;
        await WaitUntilAsync(() =>
        {
            found = _received.OfType<T>().FirstOrDefault(message => condition is null || condition(message));
            return found is not null;
        });
        return found!;
    }

    public IReadOnlyList<T> Received<T>()
    {
        lock (_lock)
        {
            return [.. _received.OfType<T>()];
        }
    }

    public async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(Patience);
        while (true)
        {
            Task changed;
            lock (_lock)
            {
                if (condition())
                {
                    return;
                }

                changed = _changed.Task;
            }

            await changed.WaitAsync(timeout.Token);
        }
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    private IReadOnlyList<InviteDto> LatestInvites() => _received.OfType<Invites>().LastOrDefault()?.Items ?? [];

    private void Record(object message)
    {
        lock (_lock)
        {
            _received.Add(message);
            if (message is GameEvent change && State is not null)
            {
                Apply(change);
            }

            var changed = _changed;
            _changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            changed.TrySetResult();
        }
    }

    private void Apply(GameEvent change)
    {
        if (change.Revision <= Revision)
        {
            return;
        }

        SawGap |= change.Revision != Revision + 1;
        var keep = change.Move is null ? change.MoveCount : change.MoveCount - 1;
        if (_moves.Count > keep)
        {
            _moves.RemoveRange(keep, _moves.Count - keep);
        }

        if (change.Move is not null)
        {
            _moves.Add(change.Move);
        }

        State = change.State;
        Revision = change.Revision;
    }

    private sealed record Started(Guid GameId);

    private sealed record Invites(IReadOnlyList<InviteDto> Items);
}
