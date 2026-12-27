using GoRoom.Contracts;
using GoRoom.Engine;
using GoRoom.Server.Auth;
using GoRoom.Server.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace GoRoom.Server.Play;

/// <summary>用戶端的唯一即時入口。只負責身分與轉送，判定都在對局室與大廳。</summary>
[Authorize]
public sealed class GoHub(
    MemberDirectory members,
    PresenceTracker presence,
    GameRegistry games,
    GameStore store,
    LobbyService lobby,
    LobbyNotifier notifier,
    TimeProvider time,
    IHostApplicationLifetime lifetime) : Hub<IGoClient>
{
    private int UserId => Context.User!.UserId();

    private PlayerDto Me => members.Find(UserId) ?? throw new HubException("找不到你的帳號，請重新登入");

    public override async Task OnConnectedAsync()
    {
        presence.Connect(UserId, Context.ConnectionId);
        await PresenceChangedAsync();
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        presence.Disconnect(UserId, Context.ConnectionId);

        // 伺服器關閉時會主動切斷所有連線，這不是玩家斷線，不可計入斷線時間。
        if (!lifetime.ApplicationStopping.IsCancellationRequested)
        {
            await PresenceChangedAsync();
        }

        await base.OnDisconnectedAsync(exception);
    }

    public Task<SessionDto> GetSession() => lobby.GetSessionAsync(Me);

    public async Task<LobbySnapshot> JoinLobby()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, LobbyNotifier.Group);
        return lobby.GetSnapshot();
    }

    public Task LeaveLobby() => Groups.RemoveFromGroupAsync(Context.ConnectionId, LobbyNotifier.Group);

    public Task<CommandResult> SendInvite(int toUserId, InviteOptions options) =>
        lobby.SendInviteAsync(Me, toUserId, options);

    public Task<CommandResult> RespondInvite(Guid inviteId, bool accept) =>
        lobby.RespondInviteAsync(Me, inviteId, accept);

    public Task<CommandResult> CancelInvite(Guid inviteId) => lobby.CancelInviteAsync(Me, inviteId);

    /// <summary>
    /// 訂閱對局並取得快照。先訂閱再取快照，期間的變動因此不會漏掉；
    /// 用戶端以 revision 略過快照已包含的事件。
    /// </summary>
    public async Task<JoinResult> JoinGame(Guid gameId)
    {
        if (games.Find(gameId) is { } room)
        {
            var group = room.ColorOf(UserId) == Stone.Empty
                ? GameRoom.WatchersGroup(gameId)
                : GameRoom.PlayersGroup(gameId);
            await Groups.AddToGroupAsync(Context.ConnectionId, group);
            return new JoinResult(CommandResult.Success, await room.GetSnapshotAsync(UserId));
        }

        if (await store.LoadAsync(gameId) is not { } game)
        {
            return new JoinResult(CommandErrors.GameNotFound, null);
        }

        var info = GameMapping.ToInfo(game.Id, game.Black.ToDto(), game.White.ToDto(), game.State.Settings);
        var you = UserId == info.Black.Id ? Stone.Black : UserId == info.White.Id ? Stone.White : Stone.Empty;
        return new JoinResult(CommandResult.Success, GameView.Snapshot(info, Match.Restore(game.State, time), you));
    }

    public async Task LeaveGame(Guid gameId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GameRoom.PlayersGroup(gameId));
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GameRoom.WatchersGroup(gameId));
    }

    public Task<CommandResult> Play(Guid gameId, Guid requestId, long turnId, int point) =>
        ExecuteAsync(gameId, requestId, (match, color) => match.Play(color, turnId, point));

    public Task<CommandResult> Pass(Guid gameId, Guid requestId, long turnId) =>
        ExecuteAsync(gameId, requestId, (match, color) => match.Pass(color, turnId));

    public Task<CommandResult> Resign(Guid gameId, Guid requestId) =>
        ExecuteAsync(gameId, requestId, (match, color) => match.Resign(color));

    public Task<CommandResult> RequestUndo(Guid gameId, Guid requestId) =>
        ExecuteAsync(gameId, requestId, (match, color) => match.RequestUndo(color));

    public Task<CommandResult> RespondUndo(Guid gameId, Guid requestId, bool accept) =>
        ExecuteAsync(gameId, requestId, (match, color) => match.RespondUndo(color, accept));

    public Task<CommandResult> MarkDead(Guid gameId, Guid requestId, int point, bool dead) =>
        ExecuteAsync(gameId, requestId, (match, _) => match.MarkDead(point, dead));

    public Task<CommandResult> ConfirmScore(Guid gameId, Guid requestId, long marksVersion) =>
        ExecuteAsync(gameId, requestId, (match, color) => match.Confirm(color, marksVersion));

    public Task<CommandResult> ResumePlay(Guid gameId, Guid requestId) =>
        ExecuteAsync(gameId, requestId, (match, _) => match.Resume());

    private async Task<CommandResult> ExecuteAsync(
        Guid gameId,
        Guid requestId,
        Func<Match, Stone, MatchError?> operation)
    {
        if (games.Find(gameId) is { } room)
        {
            return await room.ExecuteAsync(UserId, requestId, operation);
        }

        // 對局已結束並移出記憶體。最後一個操作的重送仍須回報成功。
        if (await store.LoadAsync(gameId) is not { } game)
        {
            return CommandErrors.GameNotFound;
        }

        if (UserId != game.Black.Id && UserId != game.White.Id)
        {
            return CommandErrors.NotAPlayer;
        }

        return game.Requests.Contains(new RequestKey(UserId, requestId))
            ? CommandResult.Success
            : CommandErrors.From(MatchError.GameOver);
    }

    private async Task PresenceChangedAsync()
    {
        if (games.FindByPlayer(UserId) is { } room)
        {
            await room.SyncPresenceAsync();
        }

        notifier.MarkChanged();
    }
}
