namespace GoRoom.Engine;

public enum MoveError
{
    OutOfBoard,
    Occupied,
    Suicide,
    Superko,
}

/// <summary>一手棋。<see cref="Point"/> 為 null 代表虛手。</summary>
public sealed record Move(Stone Color, int? Point, IReadOnlyList<int> Captured)
{
    public bool IsPass => Point is null;
}

/// <summary>
/// 規則狀態：盤面、手順、提子數、輪到誰與全局同形歷史。不處理時間與玩家。
/// </summary>
public sealed class GoGame
{
    private readonly PositionHistory _history = new();
    private readonly List<Move> _moves = [];
    private Board _board;

    public GoGame(int size, IReadOnlyCollection<int>? handicapStones = null)
        : this(WithHandicap(size, handicapStones), handicapStones is { Count: > 0 } ? Stone.White : Stone.Black)
    {
    }

    /// <summary>從指定盤面開始，該盤面視為本局出現過的第一個盤面。</summary>
    public GoGame(Board initial, Stone toPlay)
    {
        _board = initial.Clone();
        ToPlay = toPlay;
        _history.Push(_board);
    }

    public Stone ToPlay { get; private set; }

    public IReadOnlyList<Move> Moves => _moves;

    public int Size => _board.Size;

    /// <summary>黑方累計提掉的白子數。</summary>
    public int CapturedByBlack { get; private set; }

    /// <summary>白方累計提掉的黑子數。</summary>
    public int CapturedByWhite { get; private set; }

    /// <summary>目前盤面的複本。</summary>
    public Board Board => _board.Clone();

    public MoveError? Check(int point) => Evaluate(point, out _, out _);

    public MoveError? TryPlay(int point)
    {
        var error = Evaluate(point, out var next, out var captured);
        if (error is not null)
        {
            return error;
        }

        _board = next!;
        _history.Push(_board);
        Record(new Move(ToPlay, point, captured));
        return null;
    }

    /// <summary>虛手不受全局同形限制，也不新增盤面紀錄。</summary>
    public void Pass() => Record(new Move(ToPlay, null, []));

    /// <summary>退回一手，盤面、提子數、輪到誰與同形歷史一併還原。</summary>
    public void Undo()
    {
        if (_moves.Count == 0)
        {
            throw new InvalidOperationException("沒有可以退回的手。");
        }

        var move = _moves[^1];
        _moves.RemoveAt(_moves.Count - 1);
        ToPlay = move.Color;
        AddCaptures(move.Color, -move.Captured.Count);

        if (move.Point is { } point)
        {
            _history.Pop();
            _board[point] = Stone.Empty;
            foreach (var captured in move.Captured)
            {
                _board[captured] = move.Color.Opponent();
            }
        }
    }

    private static Board WithHandicap(int size, IReadOnlyCollection<int>? stones)
    {
        var board = new Board(size);
        foreach (var point in stones ?? [])
        {
            board[point] = Stone.Black;
        }

        return board;
    }

    private MoveError? Evaluate(int point, out Board? next, out IReadOnlyList<int> captured)
    {
        next = null;
        captured = [];

        if (!_board.Contains(point))
        {
            return MoveError.OutOfBoard;
        }

        if (_board[point] != Stone.Empty)
        {
            return MoveError.Occupied;
        }

        var board = _board.Clone();
        board[point] = ToPlay;

        // 必須先提對方的子，再算自己的氣，否則「看似禁入但可提子」會被誤判。
        var taken = RemoveCaptured(board, point);
        if (board.ChainAt(point).Liberties.Count == 0)
        {
            return MoveError.Suicide;
        }

        if (_history.Contains(board))
        {
            return MoveError.Superko;
        }

        next = board;
        captured = taken;
        return null;
    }

    private static List<int> RemoveCaptured(Board board, int point)
    {
        var opponent = board[point].Opponent();
        var taken = new List<int>();
        foreach (var neighbor in board.NeighborsOf(point))
        {
            // 前一個相鄰點可能已經把同一串提掉，這時該點已是空點。
            if (board[neighbor] != opponent)
            {
                continue;
            }

            var chain = board.ChainAt(neighbor);
            if (chain.Liberties.Count > 0)
            {
                continue;
            }

            foreach (var stone in chain.Stones)
            {
                board[stone] = Stone.Empty;
                taken.Add(stone);
            }
        }

        taken.Sort();
        return taken;
    }

    private void Record(Move move)
    {
        _moves.Add(move);
        AddCaptures(move.Color, move.Captured.Count);
        ToPlay = move.Color.Opponent();
    }

    private void AddCaptures(Stone capturer, int count)
    {
        if (capturer == Stone.Black)
        {
            CapturedByBlack += count;
        }
        else
        {
            CapturedByWhite += count;
        }
    }
}
