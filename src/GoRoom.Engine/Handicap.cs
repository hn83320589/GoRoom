namespace GoRoom.Engine;

/// <summary>讓子固定擺在 19 路的星位，依慣例順序增加。</summary>
public static class Handicap
{
    public const int BoardSize = 19;
    public const int Min = 2;
    public const int Max = 9;

    private const int Low = 3;
    private const int Mid = 9;
    private const int High = 15;

    public static IReadOnlyList<int> StonesFor(int count)
    {
        if (count == 0)
        {
            return [];
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(count, Min);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, Max);

        // 右上、左下、右下、左上
        List<(int X, int Y)> stones = [(High, Low), (Low, High), (High, High), (Low, Low)];
        if (count < 4)
        {
            stones.RemoveRange(count, 4 - count);
        }

        if (count >= 6)
        {
            stones.AddRange([(Low, Mid), (High, Mid)]);
        }

        if (count >= 8)
        {
            stones.AddRange([(Mid, Low), (Mid, High)]);
        }

        // 5、7、9 子時補天元。
        if (count >= 5 && count % 2 == 1)
        {
            stones.Add((Mid, Mid));
        }

        return [.. stones.Select(stone => stone.Y * BoardSize + stone.X)];
    }
}
