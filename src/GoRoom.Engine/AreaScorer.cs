namespace GoRoom.Engine;

/// <summary>數子法結果。<see cref="Ownership"/> 為每一點的歸屬，Empty 代表不計。</summary>
public sealed record AreaScore(int Black, int White, decimal Komi, IReadOnlyList<Stone> Ownership)
{
    /// <summary>黑方領先的目數，負值代表白勝。貼目為半目，因此不會是 0。</summary>
    public decimal BlackLead => Black - White - Komi;

    public Stone Winner => BlackLead switch
    {
        > 0 => Stone.Black,
        < 0 => Stone.White,
        _ => Stone.Empty,
    };

    public decimal Margin => Math.Abs(BlackLead);
}

public static class AreaScorer
{
    /// <summary>移除死子後計算：盤上活子加上只與單一顏色相鄰的空點。</summary>
    public static AreaScore Score(Board board, IReadOnlySet<int> deadStones, decimal komi)
    {
        var settled = board.Clone();
        foreach (var point in deadStones)
        {
            settled[point] = Stone.Empty;
        }

        var ownership = settled.Cells.ToArray();
        var visited = new HashSet<int>();
        for (var point = 0; point < settled.PointCount; point++)
        {
            if (settled[point] != Stone.Empty || visited.Contains(point))
            {
                continue;
            }

            var (region, owner) = ExploreRegion(settled, point);
            visited.UnionWith(region);
            foreach (var empty in region)
            {
                ownership[empty] = owner;
            }
        }

        return new AreaScore(
            ownership.Count(owner => owner == Stone.Black),
            ownership.Count(owner => owner == Stone.White),
            komi,
            ownership);
    }

    private static (HashSet<int> Region, Stone Owner) ExploreRegion(Board board, int start)
    {
        var region = new HashSet<int> { start };
        var pending = new Stack<int>();
        pending.Push(start);
        var touchesBlack = false;
        var touchesWhite = false;

        while (pending.TryPop(out var current))
        {
            foreach (var neighbor in board.NeighborsOf(current))
            {
                switch (board[neighbor])
                {
                    case Stone.Black:
                        touchesBlack = true;
                        break;
                    case Stone.White:
                        touchesWhite = true;
                        break;
                    default:
                        if (region.Add(neighbor))
                        {
                            pending.Push(neighbor);
                        }

                        break;
                }
            }
        }

        var owner = (touchesBlack, touchesWhite) switch
        {
            (true, false) => Stone.Black,
            (false, true) => Stone.White,
            _ => Stone.Empty,
        };
        return (region, owner);
    }
}
