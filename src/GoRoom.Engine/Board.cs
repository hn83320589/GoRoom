using System.Text;

namespace GoRoom.Engine;

/// <summary>一串相連的同色棋子，以及它的氣（相鄰且不重複的空點）。</summary>
public sealed record Chain(Stone Color, IReadOnlySet<int> Stones, IReadOnlySet<int> Liberties);

/// <summary>
/// 盤面。點以 <c>y * Size + x</c> 編號，x 由左至右、y 由上至下。
/// 只負責棋子分布與氣，不知道輪到誰，也不知道歷史。
/// </summary>
public sealed class Board
{
    private readonly Stone[] _cells;
    private readonly int[][] _neighbors;

    public Board(int size)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, 25);
        Size = size;
        _cells = new Stone[size * size];
        _neighbors = NeighborTable.For(size);
    }

    private Board(Board source)
    {
        Size = source.Size;
        _cells = (Stone[])source._cells.Clone();
        _neighbors = source._neighbors;
    }

    public int Size { get; }

    public int PointCount => _cells.Length;

    public ReadOnlySpan<Stone> Cells => _cells;

    public Stone this[int point]
    {
        get => _cells[point];
        set => _cells[point] = value;
    }

    public Board Clone() => new(this);

    public bool Contains(int point) => point >= 0 && point < _cells.Length;

    public int PointAt(int x, int y)
    {
        if (x < 0 || x >= Size || y < 0 || y >= Size)
        {
            throw new ArgumentOutOfRangeException(nameof(x), $"座標 ({x}, {y}) 不在 {Size} 路棋盤內。");
        }

        return y * Size + x;
    }

    public IReadOnlyList<int> NeighborsOf(int point) => _neighbors[point];

    /// <summary>從一子出發，走訪整串棋子並收集氣。</summary>
    public Chain ChainAt(int point)
    {
        var color = _cells[point];
        if (color == Stone.Empty)
        {
            throw new ArgumentException($"點 {point} 沒有棋子。", nameof(point));
        }

        var stones = new HashSet<int> { point };
        var liberties = new HashSet<int>();
        var pending = new Stack<int>();
        pending.Push(point);

        while (pending.TryPop(out var current))
        {
            foreach (var neighbor in _neighbors[current])
            {
                if (_cells[neighbor] == Stone.Empty)
                {
                    liberties.Add(neighbor);
                }
                else if (_cells[neighbor] == color && stones.Add(neighbor))
                {
                    pending.Push(neighbor);
                }
            }
        }

        return new Chain(color, stones, liberties);
    }

    /// <summary>盤面是否合法：每一串棋子都至少有一口氣。</summary>
    public bool EveryChainHasLiberty()
    {
        var visited = new HashSet<int>();
        for (var point = 0; point < _cells.Length; point++)
        {
            if (_cells[point] == Stone.Empty || visited.Contains(point))
            {
                continue;
            }

            var chain = ChainAt(point);
            if (chain.Liberties.Count == 0)
            {
                return false;
            }

            visited.UnionWith(chain.Stones);
        }

        return true;
    }

    /// <summary>由文字圖建立盤面：<c>X</c> 黑、<c>O</c> 白、<c>.</c> 空，空白忽略。</summary>
    public static Board Parse(string diagram)
    {
        var rows = diagram
            .Split('\n')
            .Select(row => row.Replace(" ", "").Trim())
            .Where(row => row.Length > 0)
            .ToArray();

        var board = new Board(rows.Length);
        for (var y = 0; y < rows.Length; y++)
        {
            if (rows[y].Length != rows.Length)
            {
                throw new FormatException($"第 {y + 1} 列有 {rows[y].Length} 點，應為 {rows.Length} 點。");
            }

            for (var x = 0; x < rows.Length; x++)
            {
                board[y * rows.Length + x] = rows[y][x] switch
                {
                    'X' => Stone.Black,
                    'O' => Stone.White,
                    '.' => Stone.Empty,
                    var other => throw new FormatException($"無法辨識的符號 '{other}'。"),
                };
            }
        }

        return board;
    }

    public override string ToString()
    {
        var text = new StringBuilder();
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                text.Append(_cells[y * Size + x] switch { Stone.Black => 'X', Stone.White => 'O', _ => '.' });
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    private static class NeighborTable
    {
        private static readonly int[][]?[] Cache = new int[26][][];

        // 同一路數重複計算的結果相同，因此不需要鎖。
        public static int[][] For(int size) => Cache[size] ??= Build(size);

        private static int[][] Build(int size)
        {
            var table = new int[size * size][];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var neighbors = new List<int>(4);
                    if (y > 0) { neighbors.Add((y - 1) * size + x); }
                    if (x > 0) { neighbors.Add(y * size + x - 1); }
                    if (x < size - 1) { neighbors.Add(y * size + x + 1); }
                    if (y < size - 1) { neighbors.Add((y + 1) * size + x); }
                    table[y * size + x] = [.. neighbors];
                }
            }

            return table;
        }
    }
}
