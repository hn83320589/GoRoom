using GoRoom.Contracts;
using GoRoom.Engine;
using GoRoom.Server.Data;
using Microsoft.AspNetCore.SignalR;

namespace GoRoom.Server.Play;

/// <summary>
/// 一盤進行中的對局。所有操作、計時器與連線變動都在同一個鎖內逐一處理，
/// 並且先寫入資料庫，才回應與推送。
/// </summary>
public sealed class GameRoom : IDisposable
{
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromSeconds(1);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<RequestKey> _processed;
    private readonly GameStore _store;
    private readonly IHubContext<GoHub, IGoClient> _hub;
    private readonly PresenceTracker _presence;
    private readonly TimeProvider _time;
    private readonly Action<GameRoom> _finished;
    private readonly ILogger _logger;
    private readonly Outbox _outbox;
    private readonly ITimer _deadline;
    private Match _match;
    private bool _frozen;

    public GameRoom(
        GameInfo info,
        MatchState state,
        IEnumerable<RequestKey> processed,
        GameStore store,
        IHubContext<GoHub, IGoClient> hub,
        PresenceTracker presence,
        TimeProvider time,
        Action<GameRoom> finished,
        ILogger logger)
    {
        Info = info;
        _processed = [.. processed];
        _store = store;
        _hub = hub;
        _presence = presence;
        _time = time;
        _finished = finished;
        _logger = logger;
        _outbox = new Outbox(logger);
        _match = Match.Restore(state, time);
        _deadline = time.CreateTimer(_ => _ = OnDeadlineAsync(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        ScheduleDeadline();
    }

    public GameInfo Info { get; }

    public static string PlayersGroup(Guid gameId) => $"game:{gameId}:players";

    public static string WatchersGroup(Guid gameId) => $"game:{gameId}:watchers";

    public Stone ColorOf(int userId) =>
        userId == Info.Black.Id ? Stone.Black
        : userId == Info.White.Id ? Stone.White
        : Stone.Empty;

    /// <summary>執行對局者的操作。相同的 requestId 已成功過時，直接回報成功而不再執行。</summary>
    public async Task<CommandResult> ExecuteAsync(int userId, Guid requestId, Func<Match, Stone, MatchError?> operation)
    {
        var color = ColorOf(userId);
        if (color == Stone.Empty)
        {
            return CommandErrors.NotAPlayer;
        }

        var request = new RequestKey(userId, requestId);
        await _gate.WaitAsync();
        try
        {
            if (_processed.Contains(request))
            {
                return CommandResult.Success;
            }

            if (_frozen)
            {
                return CommandErrors.Restarting;
            }

            return await ApplyAsync(match => operation(match, color), request);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>依目前的連線狀況更新雙方是否在線。以讀取現況取代傳入事件，因此不受事件先後影響。</summary>
    public Task SyncPresenceAsync() => RunInternalAsync(match =>
    {
        match.SetConnected(Stone.Black, _presence.IsOnline(Info.Black.Id));
        match.SetConnected(Stone.White, _presence.IsOnline(Info.White.Id));
    });

    public async Task<GameSnapshot> GetSnapshotAsync(int userId)
    {
        await _gate.WaitAsync();
        try
        {
            return GameView.Snapshot(Info, _match, ColorOf(userId));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>擷取目前的時間量；對局已結束時為 null。</summary>
    public async Task<TimeCheckpoint?> CaptureTimeAsync(bool freeze = false)
    {
        await _gate.WaitAsync();
        try
        {
            if (freeze)
            {
                _frozen = true;
                _deadline.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            }

            if (_match.Phase == MatchPhase.Finished)
            {
                return null;
            }

            var state = _match.Export();
            return new TimeCheckpoint(
                Info.Id,
                state.Revision,
                state.TurnElapsed,
                state.BlackDisconnected,
                state.WhiteDisconnected);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _deadline.Dispose();
        _outbox.Complete();
    }

    private async Task OnDeadlineAsync()
    {
        try
        {
            // 校正連線狀況時會先結算時間。先前的連線變動若保存失敗，也在這裡補上。
            await SyncPresenceAsync();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "對局 {GameId} 結算逾時失敗。", Info.Id);
        }
    }

    private async Task RunInternalAsync(Action<Match> operation)
    {
        await _gate.WaitAsync();
        try
        {
            if (_frozen || _match.Phase == MatchPhase.Finished)
            {
                return;
            }

            await ApplyAsync(
                match =>
                {
                    operation(match);
                    return null;
                },
                request: null);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<CommandResult> ApplyAsync(Func<Match, MatchError?> operation, RequestKey? request)
    {
        var before = _match.Export();
        var error = operation(_match);
        var changed = _match.Revision != before.Revision;
        var undoChanged = _match.PendingUndoBy != before.PendingUndoBy;
        if (!changed && !undoChanged)
        {
            ScheduleDeadline();
            return ToResult(error);
        }

        // 操作失敗但狀態仍有變動，代表操作前的結算已使對局結束。
        var succeeded = error is null ? request : null;
        try
        {
            await _store.SaveAsync(Info.Id, before.Moves.Count, _match.Export(), succeeded);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "對局 {GameId} 保存失敗，還原到操作前的狀態。", Info.Id);
            _match = Match.Restore(before, _time);
            _deadline.Change(RetryAfterFailure, Timeout.InfiniteTimeSpan);
            return CommandErrors.StorageFailed;
        }

        if (succeeded is { } key)
        {
            _processed.Add(key);
        }

        var finished = _match.Phase == MatchPhase.Finished;
        if (finished)
        {
            // 先解除「對局中」，雙方收到結果時就能立刻約下一局。
            _finished(this);
        }

        if (changed)
        {
            PostChange(before.Moves.Count);
        }

        if (undoChanged)
        {
            PostUndo(declined: _match.Revision == before.Revision && _match.PendingUndoBy == Stone.Empty);
        }

        if (finished)
        {
            Dispose();
        }
        else
        {
            ScheduleDeadline();
        }

        return ToResult(error);
    }

    private void PostChange(int previousMoveCount)
    {
        var moves = _match.Moves;
        var change = new GameEvent(
            Info.Id,
            _match.Revision,
            moves.Count,
            moves.Count > previousMoveCount ? moves[^1].ToDto(moves.Count) : null,
            GameView.State(_match));
        _outbox.Post(() => _hub.Clients
            .Groups(PlayersGroup(Info.Id), WatchersGroup(Info.Id))
            .GameChanged(change));
    }

    private void PostUndo(bool declined)
    {
        var notice = new UndoNotice(Info.Id, _match.PendingUndoBy, declined);
        _outbox.Post(() => _hub.Clients.Group(PlayersGroup(Info.Id)).UndoChanged(notice));
    }

    private void ScheduleDeadline()
    {
        var next = _match.UntilNextDeadline();
        if (!PresenceIsRecorded() && !(next < RetryAfterFailure))
        {
            // 連線變動還沒存入（例如剛才保存失敗）。不可等到下一個截止點，否則在線的人會被判斷線負。
            next = RetryAfterFailure;
        }

        if (next is not { } remaining)
        {
            _deadline.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }

        // 無條件進位到毫秒。計時器若仍提早觸發，結算會發現時間未到並重新排定。
        var milliseconds = Math.Max(0, Math.Ceiling(remaining.TotalMilliseconds));
        _deadline.Change(TimeSpan.FromMilliseconds(milliseconds), Timeout.InfiniteTimeSpan);
    }

    private bool PresenceIsRecorded() =>
        _match.IsConnected(Stone.Black) == _presence.IsOnline(Info.Black.Id)
        && _match.IsConnected(Stone.White) == _presence.IsOnline(Info.White.Id);

    private static CommandResult ToResult(MatchError? error) =>
        error is { } value ? CommandErrors.From(value) : CommandResult.Success;
}
