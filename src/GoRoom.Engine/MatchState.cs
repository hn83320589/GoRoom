namespace GoRoom.Engine;

public enum MatchPhase
{
    Playing,
    Scoring,
    Finished,
}

public enum EndReason
{
    Score,
    Resignation,
    Timeout,
    Disconnect,

    /// <summary>雙方斷線時間完全相同，同時滿時限，無勝負。</summary>
    Void,
}

public enum MatchError
{
    NotYourTurn,
    StaleTurn,
    StaleMarks,
    WrongPhase,
    GameOver,
    OutOfBoard,
    Occupied,
    Suicide,
    Superko,
    NoStoneThere,
    NothingToUndo,
    UndoAlreadyRequested,
    NoPendingUndo,
}

/// <summary>對局結果。無勝負時 <see cref="Winner"/> 為 Empty；只有數子時才有目數。</summary>
public sealed record MatchResult(
    Stone Winner,
    EndReason Reason,
    decimal? Margin = null,
    int? BlackArea = null,
    int? WhiteArea = null);

public sealed record MatchSettings(int BoardSize, int Handicap, TimeSettings Time)
{
    public const decimal EvenKomi = 7.5m;
    public const decimal HandicapKomi = 0.5m;

    /// <summary>互先黑貼 7.5 目；讓子局白先，貼 0.5 目。</summary>
    public decimal Komi => Handicap == 0 ? EvenKomi : HandicapKomi;
}

/// <summary>
/// 一盤對局的完整可保存狀態。時間只記錄「經過了多久」，不記錄時刻，
/// 因此保存到還原之間（伺服器停機）的時間不會被計入。
/// </summary>
public sealed record MatchState
{
    public required MatchSettings Settings { get; init; }
    public required IReadOnlyList<Move> Moves { get; init; }
    public required MatchPhase Phase { get; init; }
    public required PlayerClock BlackClock { get; init; }
    public required PlayerClock WhiteClock { get; init; }
    public TimeSpan TurnElapsed { get; init; }

    /// <summary>已連續斷線多久；null 代表在線。</summary>
    public TimeSpan? BlackDisconnected { get; init; }
    public TimeSpan? WhiteDisconnected { get; init; }

    public IReadOnlyList<int> DeadStones { get; init; } = [];
    public bool BlackConfirmed { get; init; }
    public bool WhiteConfirmed { get; init; }

    public long Revision { get; init; }
    public long TurnId { get; init; }
    public long MarksVersion { get; init; }

    /// <summary>最近一次「繼續對局」時的手數，之前的虛手不再計入連續虛手。</summary>
    public int ResumedAtMove { get; init; }

    /// <summary>正在等待回應的悔棋申請者；Empty 代表沒有。</summary>
    public Stone PendingUndoBy { get; init; }
    public long? BlackUndoTurn { get; init; }
    public long? WhiteUndoTurn { get; init; }

    public MatchResult? Result { get; init; }
}
