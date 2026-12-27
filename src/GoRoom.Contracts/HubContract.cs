namespace GoRoom.Contracts;

/// <summary>伺服器推送給用戶端的訊息。</summary>
public interface IGoClient
{
    Task LobbyChanged(LobbySnapshot lobby);

    Task InvitesChanged(IReadOnlyList<InviteDto> invites);

    Task InviteClosed(InviteClosed closed);

    Task GameStarted(Guid gameId);

    Task GameChanged(GameEvent change);

    Task UndoChanged(UndoNotice notice);
}

public static class HubRoutes
{
    public const string Go = "/hubs/go";
}
