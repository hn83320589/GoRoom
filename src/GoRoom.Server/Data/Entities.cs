using GoRoom.Engine;

namespace GoRoom.Server.Data;

public sealed class User
{
    public const int MaxUserNameLength = 32;

    public int Id { get; set; }
    public required string UserName { get; set; }
    public required string DisplayName { get; set; }
    public string PasswordHash { get; set; } = "";
}

/// <summary>對局目前狀態。時間欄位只記錄經過的時間量，停機時間因此不會被計入。</summary>
public sealed class Game
{
    public Guid Id { get; set; }
    public int BlackUserId { get; set; }
    public User? Black { get; set; }
    public int WhiteUserId { get; set; }
    public User? White { get; set; }

    public int BoardSize { get; set; }
    public int Handicap { get; set; }
    public TimeSpan MainTime { get; set; }
    public int Periods { get; set; }
    public TimeSpan PeriodTime { get; set; }

    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }

    public MatchPhase Phase { get; set; }
    public long Revision { get; set; }
    public long TurnId { get; set; }
    public int ResumedAtMove { get; set; }

    public TimeSpan TurnElapsed { get; set; }
    public TimeSpan BlackMainLeft { get; set; }
    public int BlackPeriodsLeft { get; set; }
    public TimeSpan? BlackDisconnected { get; set; }
    public TimeSpan WhiteMainLeft { get; set; }
    public int WhitePeriodsLeft { get; set; }
    public TimeSpan? WhiteDisconnected { get; set; }

    public long MarksVersion { get; set; }
    public List<int> DeadStones { get; set; } = [];
    public bool BlackConfirmed { get; set; }
    public bool WhiteConfirmed { get; set; }

    public Stone PendingUndoBy { get; set; }
    public long? BlackUndoTurn { get; set; }
    public long? WhiteUndoTurn { get; set; }

    public Stone? Winner { get; set; }
    public EndReason? EndReason { get; set; }
    public decimal? Margin { get; set; }
    public int? BlackArea { get; set; }
    public int? WhiteArea { get; set; }

    public List<GameMove> Moves { get; set; } = [];
}

public sealed class GameMove
{
    public Guid GameId { get; set; }

    /// <summary>第幾手，從 1 起算。</summary>
    public int Number { get; set; }
    public Stone Color { get; set; }

    /// <summary>null 代表虛手。</summary>
    public int? Point { get; set; }

    /// <summary>這一手提掉的點，讓重播不需要重新計算規則。</summary>
    public List<int> Captured { get; set; } = [];
}

/// <summary>
/// 已成功處理的操作。悔棋會刪除手順，但不會刪除這裡的紀錄，
/// 否則延遲抵達的重送會把已悔掉的一手再下一次。
/// </summary>
public sealed class ProcessedRequest
{
    public Guid GameId { get; set; }
    public int UserId { get; set; }
    public Guid RequestId { get; set; }
}
