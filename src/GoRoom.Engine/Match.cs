namespace GoRoom.Engine;

/// <summary>
/// 一盤對局：規則、棋鐘、斷線、悔棋與點目的唯一入口。
/// 不是執行緒安全的，呼叫端必須保證同一時間只有一個操作。
/// 每個操作都會先結算時間，所以即使計時器延遲，逾時後送達的操作也不會被接受。
/// </summary>
public sealed class Match
{
    public static readonly TimeSpan DisconnectLimit = TimeSpan.FromMinutes(3);

    private readonly TimeProvider _time;
    private readonly GoGame _game;
    private readonly HashSet<int> _dead = [];
    private readonly Side _black;
    private readonly Side _white;
    private Stopwatch _turn;
    private int _resumedAtMove;

    public Match(MatchSettings settings, TimeProvider time)
        : this(
            new MatchState
            {
                Settings = settings,
                Moves = [],
                Phase = MatchPhase.Playing,
                BlackClock = PlayerClock.Full(settings.Time),
                WhiteClock = PlayerClock.Full(settings.Time),
            },
            time)
    {
    }

    private Match(MatchState state, TimeProvider time)
    {
        _time = time;
        Settings = state.Settings;
        _game = new GoGame(Settings.BoardSize, Handicap.StonesFor(Settings.Handicap));
        Replay(state.Moves);

        // 同一個時間點作為所有計時的起點，雙方斷線時間相同時才能精確比較。
        var now = time.GetTimestamp();
        Phase = state.Phase;
        _turn = new Stopwatch(state.TurnElapsed, now);
        _black = Side.From(state.BlackClock, state.BlackDisconnected, state.BlackConfirmed, state.BlackUndoTurn, now);
        _white = Side.From(state.WhiteClock, state.WhiteDisconnected, state.WhiteConfirmed, state.WhiteUndoTurn, now);
        _dead.UnionWith(state.DeadStones);
        _resumedAtMove = state.ResumedAtMove;
        Revision = state.Revision;
        TurnId = state.TurnId;
        MarksVersion = state.MarksVersion;
        PendingUndoBy = state.PendingUndoBy;
        Result = state.Result;
    }

    public MatchSettings Settings { get; }

    public MatchPhase Phase { get; private set; }

    public MatchResult? Result { get; private set; }

    /// <summary>任何公開狀態變動都會增加。悔棋申請屬於對局者私訊，不會增加。</summary>
    public long Revision { get; private set; }

    /// <summary>輪次變動（落子、虛手、悔棋、繼續對局）時增加，用來拒絕過期的落子。</summary>
    public long TurnId { get; private set; }

    /// <summary>死子標記變動時增加，用來拒絕針對舊標記的確認。</summary>
    public long MarksVersion { get; private set; }

    public Stone PendingUndoBy { get; private set; }

    public Stone ToPlay => _game.ToPlay;

    public IReadOnlyList<Move> Moves => _game.Moves;

    public Board Board => _game.Board;

    public int CapturedByBlack => _game.CapturedByBlack;

    public int CapturedByWhite => _game.CapturedByWhite;

    public IReadOnlyCollection<int> DeadStones => _dead;

    /// <summary>從保存的狀態還原。手順會重新走過一次規則引擎，以重建盤面與同形歷史。</summary>
    public static Match Restore(MatchState state, TimeProvider time) => new(state, time);

    public bool IsConnected(Stone color) => SideOf(color).Disconnected is null;

    public bool HasConfirmed(Stone color) => SideOf(color).Confirmed;

    public ClockReading ReadClock(Stone color)
    {
        var elapsed = Phase == MatchPhase.Playing && color == ToPlay ? _turn.Elapsed(_time) : TimeSpan.Zero;
        return SideOf(color).Clock.Read(elapsed, Settings.Time.Period);
    }

    public AreaScore Score() => AreaScorer.Score(_game.Board, _dead, Settings.Komi);

    public MatchError? Play(Stone color, long turnId, int point)
    {
        if (CheckTurn(color, turnId) is { } error)
        {
            return error;
        }

        if (_game.TryPlay(point) is { } moveError)
        {
            return ToMatchError(moveError);
        }

        CompleteTurn(color);
        return null;
    }

    public MatchError? Pass(Stone color, long turnId)
    {
        if (CheckTurn(color, turnId) is { } error)
        {
            return error;
        }

        _game.Pass();
        CompleteTurn(color);
        if (ConsecutivePasses() >= 2)
        {
            Phase = MatchPhase.Scoring;
            ResetMarks();
        }

        return null;
    }

    public MatchError? Resign(Stone color)
    {
        if (CheckActive() is { } error)
        {
            return error;
        }

        Finish(new MatchResult(color.Opponent(), EndReason.Resignation));
        return null;
    }

    public MatchError? RequestUndo(Stone color)
    {
        if (CheckPhase(MatchPhase.Playing) is { } error)
        {
            return error;
        }

        if (PendingUndoBy != Stone.Empty || SideOf(color).UndoTurn == TurnId)
        {
            return MatchError.UndoAlreadyRequested;
        }

        if (Moves.Count < PliesToUndo(color))
        {
            return MatchError.NothingToUndo;
        }

        PendingUndoBy = color;
        SideOf(color).UndoTurn = TurnId;
        return null;
    }

    public MatchError? RespondUndo(Stone color, bool accept)
    {
        if (CheckPhase(MatchPhase.Playing) is { } error)
        {
            return error;
        }

        if (PendingUndoBy == Stone.Empty || PendingUndoBy != color.Opponent())
        {
            return MatchError.NoPendingUndo;
        }

        var requester = PendingUndoBy;
        PendingUndoBy = Stone.Empty;
        if (accept)
        {
            Undo(PliesToUndo(requester));
        }

        return null;
    }

    /// <summary>
    /// 以整串相連的棋子為單位標為死子或活子，並取消雙方的確認。
    /// 指定結果而非切換，雙方同時點同一塊棋時才不會互相抵銷；已是該狀態時不算更動。
    /// </summary>
    public MatchError? MarkDead(int point, bool dead)
    {
        if (CheckPhase(MatchPhase.Scoring) is { } error)
        {
            return error;
        }

        var board = _game.Board;
        if (!board.Contains(point))
        {
            return MatchError.OutOfBoard;
        }

        if (board[point] == Stone.Empty)
        {
            return MatchError.NoStoneThere;
        }

        if (_dead.Contains(point) == dead)
        {
            return null;
        }

        var stones = board.ChainAt(point).Stones;
        if (dead)
        {
            _dead.UnionWith(stones);
        }
        else
        {
            _dead.ExceptWith(stones);
        }

        MarksVersion++;
        _black.Confirmed = _white.Confirmed = false;
        Revision++;
        return null;
    }

    /// <param name="color">確認的一方。</param>
    /// <param name="marksVersion">確認者看到的標記版本；與目前不同時代表對方剛改過標記。</param>
    public MatchError? Confirm(Stone color, long marksVersion)
    {
        if (CheckPhase(MatchPhase.Scoring) is { } error)
        {
            return error;
        }

        if (marksVersion != MarksVersion)
        {
            return MatchError.StaleMarks;
        }

        SideOf(color).Confirmed = true;
        if (_black.Confirmed && _white.Confirmed)
        {
            var score = Score();
            Finish(new MatchResult(score.Winner, EndReason.Score, score.Margin, score.Black, score.White));
        }
        else
        {
            Revision++;
        }

        return null;
    }

    /// <summary>離開點目階段，由輪到的一方接著下。</summary>
    public MatchError? Resume()
    {
        if (CheckPhase(MatchPhase.Scoring) is { } error)
        {
            return error;
        }

        Phase = MatchPhase.Playing;
        _resumedAtMove = Moves.Count;
        ResetMarks();
        BeginTurn();
        Revision++;
        return null;
    }

    public void SetConnected(Stone color, bool connected)
    {
        if (Settle() || Phase == MatchPhase.Finished || IsConnected(color) == connected)
        {
            return;
        }

        SideOf(color).Disconnected = connected ? null : new Stopwatch(TimeSpan.Zero, _time.GetTimestamp());
        Revision++;
    }

    /// <summary>
    /// 依目前時間結算棋鐘與斷線。多個截止點同時過期時，以最早的截止點決定結果，
    /// 不受處理順序影響。
    /// </summary>
    /// <returns>本次結算使對局結束時為 true。</returns>
    public bool Settle()
    {
        if (Deadlines() is not { } deadlines || deadlines.Earliest > TimeSpan.Zero)
        {
            return false;
        }

        if (deadlines.Clock == deadlines.Earliest)
        {
            Finish(new MatchResult(ToPlay.Opponent(), EndReason.Timeout));
        }
        else if (deadlines.Black == deadlines.White)
        {
            Finish(new MatchResult(Stone.Empty, EndReason.Void));
        }
        else
        {
            var winner = deadlines.Black == deadlines.Earliest ? Stone.White : Stone.Black;
            Finish(new MatchResult(winner, EndReason.Disconnect));
        }

        return true;
    }

    /// <summary>距離下一個可能結束對局的時間點還有多久；沒有時為 null。</summary>
    public TimeSpan? UntilNextDeadline() =>
        Deadlines() is { } deadlines && deadlines.Earliest < TimeSpan.MaxValue ? deadlines.Earliest : null;

    public MatchState Export()
    {
        var now = _time.GetTimestamp();
        return new MatchState
        {
            Settings = Settings,
            Moves = [.. Moves],
            Phase = Phase,
            BlackClock = _black.Clock,
            WhiteClock = _white.Clock,
            TurnElapsed = Phase == MatchPhase.Playing ? _turn.Elapsed(_time, now) : TimeSpan.Zero,
            BlackDisconnected = _black.Disconnected?.Elapsed(_time, now),
            WhiteDisconnected = _white.Disconnected?.Elapsed(_time, now),
            DeadStones = [.. _dead.Order()],
            BlackConfirmed = _black.Confirmed,
            WhiteConfirmed = _white.Confirmed,
            Revision = Revision,
            TurnId = TurnId,
            MarksVersion = MarksVersion,
            ResumedAtMove = _resumedAtMove,
            PendingUndoBy = PendingUndoBy,
            BlackUndoTurn = _black.UndoTurn,
            WhiteUndoTurn = _white.UndoTurn,
            Result = Result,
        };
    }

    private void Replay(IReadOnlyList<Move> moves)
    {
        foreach (var move in moves)
        {
            if (move.Point is not { } point)
            {
                _game.Pass();
            }
            else if (_game.TryPlay(point) is { } error)
            {
                throw new InvalidOperationException($"保存的手順在第 {_game.Moves.Count + 1} 手不合法：{error}。");
            }
        }
    }

    private Side SideOf(Stone color) => color switch
    {
        Stone.Black => _black,
        Stone.White => _white,
        _ => throw new ArgumentOutOfRangeException(nameof(color), color, "必須是黑或白。"),
    };

    private MatchError? CheckActive()
    {
        Settle();
        return Phase == MatchPhase.Finished ? MatchError.GameOver : null;
    }

    private MatchError? CheckPhase(MatchPhase expected) =>
        CheckActive() ?? (Phase == expected ? null : MatchError.WrongPhase);

    private MatchError? CheckTurn(Stone color, long turnId)
    {
        if (CheckPhase(MatchPhase.Playing) is { } error)
        {
            return error;
        }

        if (color != ToPlay)
        {
            return MatchError.NotYourTurn;
        }

        return turnId == TurnId ? null : MatchError.StaleTurn;
    }

    private void CompleteTurn(Stone color)
    {
        ChargeClock(color);
        PendingUndoBy = Stone.Empty;
        BeginTurn();
        Revision++;
    }

    private void ChargeClock(Stone color)
    {
        var side = SideOf(color);
        side.Clock = side.Clock.After(_turn.Elapsed(_time), Settings.Time.Period);
    }

    private void BeginTurn()
    {
        _turn = new Stopwatch(TimeSpan.Zero, _time.GetTimestamp());
        TurnId++;
    }

    /// <summary>退回到申請者上一手之前：最後一手是自己下的退一手，否則退兩手。</summary>
    private int PliesToUndo(Stone requester) => ToPlay == requester ? 2 : 1;

    private void Undo(int plies)
    {
        var mover = ToPlay;
        for (var i = 0; i < plies; i++)
        {
            _game.Undo();
        }

        if (ToPlay == mover)
        {
            // 前後輪到同一方時棋鐘繼續走，避免以悔棋刷新讀秒。
            TurnId++;
        }
        else
        {
            ChargeClock(mover);
            BeginTurn();
        }

        _resumedAtMove = Math.Min(_resumedAtMove, Moves.Count);
        Revision++;
    }

    private int ConsecutivePasses()
    {
        var count = 0;
        for (var i = Moves.Count - 1; i >= _resumedAtMove && Moves[i].IsPass; i--)
        {
            count++;
        }

        return count;
    }

    private void ResetMarks()
    {
        _dead.Clear();
        _black.Confirmed = _white.Confirmed = false;
        MarksVersion++;
    }

    private void Finish(MatchResult result)
    {
        if (Phase == MatchPhase.Playing)
        {
            ChargeClock(ToPlay);
        }

        Phase = MatchPhase.Finished;
        Result = result;
        PendingUndoBy = Stone.Empty;
        Revision++;
    }

    private DeadlineSet? Deadlines()
    {
        if (Phase == MatchPhase.Finished)
        {
            return null;
        }

        var now = _time.GetTimestamp();
        var clock = Phase == MatchPhase.Playing
            ? SideOf(ToPlay).Clock.Budget(Settings.Time.Period) - _turn.Elapsed(_time, now)
            : TimeSpan.MaxValue;
        return new DeadlineSet(clock, UntilForfeit(_black), UntilForfeit(_white));

        TimeSpan UntilForfeit(Side side) =>
            side.Disconnected is { } since ? DisconnectLimit - since.Elapsed(_time, now) : TimeSpan.MaxValue;
    }

    private static MatchError ToMatchError(MoveError error) => error switch
    {
        MoveError.OutOfBoard => MatchError.OutOfBoard,
        MoveError.Occupied => MatchError.Occupied,
        MoveError.Suicide => MatchError.Suicide,
        MoveError.Superko => MatchError.Superko,
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, null),
    };

    private readonly record struct DeadlineSet(TimeSpan Clock, TimeSpan Black, TimeSpan White)
    {
        public TimeSpan Earliest => new(Math.Min(Clock.Ticks, Math.Min(Black.Ticks, White.Ticks)));
    }

    /// <summary>從某個時間戳起算，加上先前已累計的時間。</summary>
    private readonly record struct Stopwatch(TimeSpan Base, long StartedAt)
    {
        public TimeSpan Elapsed(TimeProvider time) => Elapsed(time, time.GetTimestamp());

        public TimeSpan Elapsed(TimeProvider time, long now) => Base + time.GetElapsedTime(StartedAt, now);
    }

    private sealed class Side
    {
        public required PlayerClock Clock { get; set; }
        public Stopwatch? Disconnected { get; set; }
        public bool Confirmed { get; set; }
        public long? UndoTurn { get; set; }

        public static Side From(PlayerClock clock, TimeSpan? disconnected, bool confirmed, long? undoTurn, long now) => new()
        {
            Clock = clock,
            Disconnected = disconnected is { } elapsed ? new Stopwatch(elapsed, now) : null,
            Confirmed = confirmed,
            UndoTurn = undoTurn,
        };
    }
}
