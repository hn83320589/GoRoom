using GoRoom.Engine;

namespace GoRoom.Engine.Tests;

public class CaptureTests
{
    [Fact]
    public void 沒有氣的單子會被提掉()
    {
        var game = new GoGame(Board.Parse("""
            . X .
            X O .
            . X .
            """), Stone.Black);

        Assert.Null(game.TryPlay(Point(game, 2, 1)));

        Assert.Equal(Stone.Empty, game.Board[Point(game, 1, 1)]);
        Assert.Equal(1, game.CapturedByBlack);
        Assert.Equal([Point(game, 1, 1)], game.Moves[^1].Captured);
    }

    [Fact]
    public void 相連的多子會一起被提掉()
    {
        var game = new GoGame(Board.Parse("""
            . X X . .
            X O O . .
            . X O X .
            . . X . .
            . . . . .
            """), Stone.Black);

        Assert.Null(game.TryPlay(Point(game, 3, 1)));

        Assert.Equal(3, game.CapturedByBlack);
        Assert.Equal(Board.Parse("""
            . X X . .
            X . . X .
            . X . X .
            . . X . .
            . . . . .
            """).ToString(), game.Board.ToString());
    }

    [Fact]
    public void 一手可以同時提掉兩塊不相連的棋()
    {
        var game = new GoGame(Board.Parse("""
            X O . O X
            . X . X .
            . . . . .
            . . . . .
            . . . . .
            """), Stone.Black);

        Assert.Null(game.TryPlay(Point(game, 2, 0)));

        Assert.Equal(2, game.CapturedByBlack);
        Assert.Equal([Point(game, 1, 0), Point(game, 3, 0)], game.Moves[^1].Captured);
    }

    [Fact]
    public void 同一串從兩個方向相鄰時只計算一次提子()
    {
        // 黑下 (1,1) 時，白棋同一串同時位於它的上方與左方。
        var game = new GoGame(Board.Parse("""
            O O X
            O . X
            X X .
            """), Stone.Black);

        Assert.Null(game.TryPlay(Point(game, 1, 1)));

        Assert.Equal(3, game.CapturedByBlack);
    }

    [Fact]
    public void 白方提子計入白方()
    {
        var game = new GoGame(Board.Parse("""
            X O .
            . . .
            . . .
            """), Stone.White);

        Assert.Null(game.TryPlay(Point(game, 0, 1)));

        Assert.Equal(1, game.CapturedByWhite);
        Assert.Equal(0, game.CapturedByBlack);
    }

    [Fact]
    public void 單子禁入點會被拒絕且盤面不變()
    {
        var game = new GoGame(Board.Parse("""
            . O .
            O . .
            . . .
            """), Stone.Black);
        var before = game.Board.ToString();

        Assert.Equal(MoveError.Suicide, game.TryPlay(Point(game, 0, 0)));

        Assert.Equal(before, game.Board.ToString());
        Assert.Equal(Stone.Black, game.ToPlay);
        Assert.Empty(game.Moves);
    }

    [Fact]
    public void 多子自殺也是禁入點()
    {
        var game = new GoGame(Board.Parse("""
            . X O
            O O .
            . . .
            """), Stone.Black);

        Assert.Equal(MoveError.Suicide, game.TryPlay(Point(game, 0, 0)));
    }

    [Fact]
    public void 看似禁入但可以提子時合法()
    {
        // 黑下 (0,0) 後自己沒有氣，但白 (1,0) 也沒有氣，先提白子便有氣。
        var game = new GoGame(Board.Parse("""
            . O X
            O X .
            . X .
            """), Stone.Black);

        Assert.Null(game.TryPlay(Point(game, 0, 0)));

        Assert.Equal(Stone.Black, game.Board[Point(game, 0, 0)]);
        Assert.Equal(Stone.Empty, game.Board[Point(game, 1, 0)]);
        Assert.Equal(1, game.CapturedByBlack);
    }

    [Fact]
    public void 已有棋子的點會被拒絕()
    {
        var game = new GoGame(9);
        Assert.Null(game.TryPlay(40));

        Assert.Equal(MoveError.Occupied, game.TryPlay(40));
        Assert.Equal(Stone.White, game.ToPlay);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(81)]
    public void 盤外的點會被拒絕(int point) =>
        Assert.Equal(MoveError.OutOfBoard, new GoGame(9).TryPlay(point));

    [Fact]
    public void 棋串的氣不重複計算()
    {
        var board = Board.Parse("""
            X X .
            X . .
            . . .
            """);

        // (1,1) 同時與兩顆黑子相鄰，只能算一口氣。
        Assert.Equal(3, board.ChainAt(0).Liberties.Count);
    }

    private static int Point(GoGame game, int x, int y) => y * game.Size + x;
}
