using GoRoom.Engine;

namespace GoRoom.Engine.Tests;

public class SuperkoTests
{
    [Fact]
    public void 單劫不可立即回提()
    {
        var game = SingleKo();
        Assert.Null(game.TryPlay(At(2, 1)));

        Assert.Equal(MoveError.Superko, game.TryPlay(At(1, 1)));
    }

    [Fact]
    public void 找劫材之後可以回提()
    {
        var game = SingleKo();
        Assert.Null(game.TryPlay(At(2, 1)));
        Assert.Null(game.TryPlay(At(4, 4)));
        Assert.Null(game.TryPlay(At(4, 3)));

        Assert.Null(game.TryPlay(At(1, 1)));
        Assert.Equal(1, game.CapturedByWhite);
    }

    [Fact]
    public void 雙方虛手之後仍不可恢復曾出現的盤面()
    {
        var game = SingleKo();
        Assert.Null(game.TryPlay(At(2, 1)));
        game.Pass();
        game.Pass();

        Assert.Equal(MoveError.Superko, game.TryPlay(At(1, 1)));
    }

    [Fact]
    public void 虛手不受全局同形限制()
    {
        var game = new GoGame(9);
        game.Pass();
        game.Pass();
        game.Pass();

        Assert.Equal(3, game.Moves.Count);
        Assert.Equal(Stone.White, game.ToPlay);
    }

    [Fact]
    public void 三劫循環在回到原盤面的那一手被擋下()
    {
        // 三個劫由上而下，中間的劫由黑方佔有。黑白輪流提劫，第六手會回到初始盤面。
        var game = new GoGame(Board.Parse("""
            . X O . . . . . .
            X O . O . . . . .
            . X O . . . . . .
            . X O . . . . . .
            X . X O . . . . .
            . X O . . . . . .
            . X O . . . . . .
            X O . O . . . . .
            . X O . . . . . .
            """), Stone.Black);

        Assert.Null(game.TryPlay(P(2, 1)));
        Assert.Null(game.TryPlay(P(1, 4)));
        Assert.Null(game.TryPlay(P(2, 7)));
        Assert.Null(game.TryPlay(P(1, 1)));
        Assert.Null(game.TryPlay(P(2, 4)));

        Assert.Equal(MoveError.Superko, game.TryPlay(P(1, 7)));

        static int P(int x, int y) => y * 9 + x;
    }

    [Fact]
    public void 悔棋後盤面提子數與輪到誰都還原()
    {
        var game = SingleKo();
        var before = game.Board.ToString();
        Assert.Null(game.TryPlay(At(2, 1)));
        Assert.Equal(1, game.CapturedByBlack);

        game.Undo();

        Assert.Equal(before, game.Board.ToString());
        Assert.Equal(0, game.CapturedByBlack);
        Assert.Equal(Stone.Black, game.ToPlay);
        Assert.Empty(game.Moves);
    }

    [Fact]
    public void 悔棋後同形歷史一併還原()
    {
        var game = SingleKo();
        Assert.Null(game.TryPlay(At(2, 1)));
        game.Undo();

        // 若「提劫後的盤面」還留在歷史裡，同一手會被誤判為全局同形。
        Assert.Null(game.TryPlay(At(2, 1)));
        // 提劫前的盤面仍在歷史裡，所以依然不可立即回提。
        Assert.Equal(MoveError.Superko, game.TryPlay(At(1, 1)));
    }

    [Fact]
    public void 退回虛手不影響同形歷史()
    {
        var game = SingleKo();
        Assert.Null(game.TryPlay(At(2, 1)));
        game.Pass();
        game.Undo();

        Assert.Equal(Stone.White, game.ToPlay);
        Assert.Equal(MoveError.Superko, game.TryPlay(At(1, 1)));
    }

    [Fact]
    public void 沒有手順時不能退回() =>
        Assert.Throws<InvalidOperationException>(() => new GoGame(9).Undo());

    private static int At(int x, int y) => y * 5 + x;

    private static GoGame SingleKo() => new(Board.Parse("""
        . X O . .
        X O . O .
        . X O . .
        . . . . .
        . . . . .
        """), Stone.Black);
}
