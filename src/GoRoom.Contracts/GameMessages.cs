using GoRoom.Engine;

namespace GoRoom.Contracts;

public sealed record PlayerDto(int Id, string Name);

public sealed record TimeSettingsDto(int MainSeconds, int Periods, int PeriodSeconds);

/// <summary>一手棋。<see cref="Point"/> 為 y * 路數 + x，null 代表虛手。</summary>
public sealed record MoveDto(int Number, Stone Color, int? Point, IReadOnlyList<int> Captured);

/// <summary>送出訊息那一刻的剩餘時間，由前端自行倒數。</summary>
public sealed record ClockDto(long MainMs, int Periods, long PeriodLeftMs);

public sealed record SideDto(ClockDto Clock, int Captures, bool Connected, bool Confirmed);

public sealed record ResultDto(
    Stone Winner,
    EndReason Reason,
    decimal? Margin,
    int? BlackArea,
    int? WhiteArea);

/// <summary>數子結果。<see cref="Ownership"/> 每點一個字元：X 黑、O 白、. 不計。</summary>
public sealed record ScoreDto(int Black, int White, decimal BlackLead, string Ownership);

public sealed record GameInfo(
    Guid Id,
    PlayerDto Black,
    PlayerDto White,
    int BoardSize,
    int Handicap,
    decimal Komi,
    TimeSettingsDto Time,
    IReadOnlyList<int> HandicapStones);

public sealed record GameStateDto(
    MatchPhase Phase,
    Stone ToPlay,
    long TurnId,
    long MarksVersion,
    SideDto Black,
    SideDto White,
    IReadOnlyList<int> DeadStones,
    ScoreDto? Score,
    ResultDto? Result);

/// <summary>加入對局或重新連線時取得的完整狀態。</summary>
/// <param name="You">Empty 代表觀戰者。</param>
/// <param name="PendingUndoBy">觀戰者一律收到 Empty。</param>
public sealed record GameSnapshot(
    GameInfo Info,
    long Revision,
    IReadOnlyList<MoveDto> Moves,
    GameStateDto State,
    Stone You,
    Stone PendingUndoBy);

/// <summary>
/// 對局的公開變動。收到後將手順截到 <see cref="MoveCount"/>（悔棋時會變短），
/// 有 <see cref="Move"/> 時再加上這一手。
/// </summary>
public sealed record GameEvent(Guid GameId, long Revision, int MoveCount, MoveDto? Move, GameStateDto State);

/// <summary>悔棋申請的變動，只送給對局雙方。</summary>
public sealed record UndoNotice(Guid GameId, Stone PendingUndoBy, bool Declined);

public sealed record CommandResult(bool Ok, string? Code = null, string? Message = null)
{
    public static readonly CommandResult Success = new(true);
}

public sealed record JoinResult(CommandResult Result, GameSnapshot? Snapshot);
