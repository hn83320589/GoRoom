namespace GoRoom.Engine;

/// <summary>
/// 本局出現過的盤面，供全局同形判定使用。
/// 雜湊只用來快速篩選，雜湊相同時會逐點比對，因此不會因碰撞而誤判。
/// </summary>
internal sealed class PositionHistory
{
    private readonly Stack<(ulong Hash, Stone[] Cells)> _positions = new();
    private readonly Dictionary<ulong, List<Stone[]>> _byHash = [];

    public int Count => _positions.Count;

    public bool Contains(Board board) =>
        _byHash.TryGetValue(Zobrist.Hash(board), out var candidates)
        && candidates.Any(cells => board.Cells.SequenceEqual(cells));

    public void Push(Board board)
    {
        var hash = Zobrist.Hash(board);
        var cells = board.Cells.ToArray();
        _positions.Push((hash, cells));

        if (!_byHash.TryGetValue(hash, out var sameHash))
        {
            _byHash[hash] = sameHash = [];
        }

        sameHash.Add(cells);
    }

    public void Pop()
    {
        var (hash, cells) = _positions.Pop();
        var sameHash = _byHash[hash];
        sameHash.Remove(cells);
        if (sameHash.Count == 0)
        {
            _byHash.Remove(hash);
        }
    }
}

internal static class Zobrist
{
    private const int MaxPoints = 25 * 25;

    // 固定種子：同一盤面在任何一次執行都得到相同雜湊，方便除錯。
    private static readonly ulong[] Keys = CreateKeys();

    public static ulong Hash(Board board)
    {
        var hash = 0UL;
        var cells = board.Cells;
        for (var point = 0; point < cells.Length; point++)
        {
            if (cells[point] != Stone.Empty)
            {
                hash ^= Keys[point * 2 + (int)cells[point] - 1];
            }
        }

        return hash;
    }

    private static ulong[] CreateKeys()
    {
        var random = new Random(20261227);
        var keys = new ulong[MaxPoints * 2];
        for (var i = 0; i < keys.Length; i++)
        {
            keys[i] = (ulong)random.NextInt64(long.MinValue, long.MaxValue);
        }

        return keys;
    }
}
