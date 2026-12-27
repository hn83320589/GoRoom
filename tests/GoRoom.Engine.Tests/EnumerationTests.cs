using GoRoom.Engine;

namespace GoRoom.Engine.Tests;

/// <summary>窮舉小棋盤的所有盤面，以正式引擎的氣數判定計算合法盤面數。</summary>
public class EnumerationTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 57)]
    [InlineData(3, 12_675)]
    public void 合法盤面數與已知值相同(int size, int expected)
    {
        var points = size * size;
        var total = (int)Math.Pow(3, points);
        var legal = 0;

        for (var code = 0; code < total; code++)
        {
            var board = new Board(size);
            var rest = code;
            for (var point = 0; point < points; point++)
            {
                board[point] = (Stone)(rest % 3);
                rest /= 3;
            }

            if (board.EveryChainHasLiberty())
            {
                legal++;
            }
        }

        Assert.Equal(expected, legal);
    }
}
