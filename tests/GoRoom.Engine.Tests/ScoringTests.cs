using GoRoom.Engine;

namespace GoRoom.Engine.Tests;

public class ScoringTests
{
    private static readonly HashSet<int> NoDead = [];

    [Fact]
    public void 手算盤面一_中央單官不計()
    {
        var board = Board.Parse("""
            . X . O .
            . X . O .
            . X . O .
            . X . O .
            . X . O .
            """);

        var score = AreaScorer.Score(board, NoDead, 7.5m);

        Assert.Equal((10, 10), (score.Black, score.White));
        Assert.Equal(Stone.White, score.Winner);
        Assert.Equal(7.5m, score.Margin);
    }

    [Fact]
    public void 手算盤面二_死子移除後該區歸對方()
    {
        var board = Board.Parse("""
            . . X O .
            . O X O .
            . . X O .
            . . X O .
            . . X O .
            """);

        var score = AreaScorer.Score(board, new HashSet<int> { 6 }, 0.5m);

        // 黑：5 子 + 左側 10 點；白：5 子 + 右側 5 點。
        Assert.Equal((15, 10), (score.Black, score.White));
        Assert.Equal(Stone.Black, score.Winner);
        Assert.Equal(4.5m, score.Margin);
    }

    [Fact]
    public void 未標記的死子會使該區不計()
    {
        var board = Board.Parse("""
            . . X O .
            . O X O .
            . . X O .
            . . X O .
            . . X O .
            """);

        var score = AreaScorer.Score(board, NoDead, 0.5m);

        Assert.Equal((5, 11), (score.Black, score.White));
    }

    [Fact]
    public void 手算盤面三_雙活的共用氣不計()
    {
        // 上方白 6 子與黑 7 子共用 (3,0)、(3,1) 兩口氣，誰先填誰被提，構成雙活。
        var board = Board.Parse("""
            X O O . X X O
            X O O . X X O
            X O O X X X O
            X X X O O O O
            . . X O . . .
            . . X O . . .
            . . X O . . .
            """);

        var score = AreaScorer.Score(board, NoDead, 7.5m);

        // 黑：16 子 + 左下 6 點；白：16 子 + 右下 9 點；共用氣 2 點不計。
        Assert.Equal((22, 25), (score.Black, score.White));
        Assert.Equal(2, score.Ownership.Count(owner => owner == Stone.Empty));
        Assert.Equal(Stone.White, score.Winner);
        Assert.Equal(10.5m, score.Margin);
    }

    [Fact]
    public void 空盤雙方都是零()
    {
        var score = AreaScorer.Score(new Board(9), NoDead, 7.5m);

        Assert.Equal((0, 0), (score.Black, score.White));
        Assert.Equal(7.5m, score.Margin);
    }
}
