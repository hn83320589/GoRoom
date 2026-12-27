namespace GoRoom.Contracts;

/// <summary>發出約局者希望執的顏色；Random 為猜先。</summary>
public enum ColorChoice
{
    Random,
    Black,
    White,
}

public enum InviteCloseReason
{
    Accepted,
    Declined,
    Expired,
    Cancelled,
}

public sealed record InviteOptions(int BoardSize, int Handicap, TimeSettingsDto Time, ColorChoice Color);

public sealed record InviteDto(Guid Id, PlayerDto From, PlayerDto To, InviteOptions Options, long ExpiresInMs);

public sealed record InviteClosed(Guid InviteId, PlayerDto From, PlayerDto To, InviteCloseReason Reason);

public sealed record LobbyMember(int Id, string Name, bool Online, Guid? GameId);

public sealed record LobbySnapshot(IReadOnlyList<LobbyMember> Members, IReadOnlyList<GameInfo> Games);

/// <summary>連線後的個人狀態，用來回到進行中的對局與恢復約局畫面。</summary>
public sealed record SessionDto(PlayerDto Me, Guid? ActiveGameId, IReadOnlyList<InviteDto> Invites);
