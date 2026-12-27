using GoRoom.Engine;

namespace GoRoom.Engine.Tests;

public class HandicapTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public void 讓子都擺在不重複的星位(int count)
    {
        int[] star = [3, 9, 15];
        var stones = Handicap.StonesFor(count);

        Assert.Equal(count, stones.Distinct().Count());
        Assert.All(stones, p => Assert.True(star.Contains(p % 19) && star.Contains(p / 19)));
        Assert.Equal(count is 5 or 7 or 9, stones.Contains(9 * 19 + 9));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(-1)]
    public void 超出範圍的讓子數會被拒絕(int count) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Handicap.StonesFor(count));

    [Fact]
    public void 讓子局由白方先下()
    {
        var game = new GoGame(19, Handicap.StonesFor(4));

        Assert.Equal(Stone.White, game.ToPlay);
        Assert.Equal(4, game.Board.Cells.ToArray().Count(cell => cell == Stone.Black));
    }
}
