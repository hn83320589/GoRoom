using GoRoom.Engine;

namespace GoRoom.Engine.Tests;

public class SgfWriterTests
{
    private static readonly TimeSettings Time = new(TimeSpan.FromMinutes(10), 3, TimeSpan.FromSeconds(30));

    [Fact]
    public void 互先局的標頭手順與結果()
    {
        var sgf = SgfWriter.Write(new SgfRecord(
            "林", "陳", new DateOnly(2026, 12, 27), new MatchSettings(9, 0, Time),
            [new Move(Stone.Black, 2 * 9 + 6, []), new Move(Stone.White, null, [])],
            new MatchResult(Stone.Black, EndReason.Score, 3.5m)));

        Assert.StartsWith("(;GM[1]FF[4]CA[UTF-8]", sgf);
        Assert.Contains("SZ[9]", sgf);
        Assert.Contains("KM[7.5]", sgf);
        Assert.Contains("PB[林]PW[陳]", sgf);
        Assert.Contains("DT[2026-12-27]", sgf);
        Assert.Contains("TM[600]OT[3x30 byo-yomi]", sgf);
        Assert.Contains("RE[B+3.5]", sgf);
        Assert.Contains(";B[gc]", sgf);
        Assert.Contains(";W[]", sgf);
        Assert.DoesNotContain("HA[", sgf);
    }

    [Fact]
    public void 讓子局包含讓子數位置與白先()
    {
        var sgf = SgfWriter.Write(new SgfRecord(
            "甲", "乙", new DateOnly(2026, 1, 1), new MatchSettings(19, 2, Time), [], null));

        Assert.Contains("KM[0.5]", sgf);
        Assert.Contains("HA[2]AB[pd][dp]PL[W]", sgf);
    }

    [Theory]
    [InlineData("a]b", @"a\]b")]
    [InlineData(@"a\b", @"a\\b")]
    [InlineData(@"\]", @"\\\]")]
    [InlineData("a\nb", "a b")]
    public void 特殊字元會跳脫(string name, string expected) => Assert.Equal(expected, SgfWriter.Escape(name));

    [Theory]
    [InlineData(Stone.White, EndReason.Resignation, "W+R")]
    [InlineData(Stone.Black, EndReason.Timeout, "B+T")]
    [InlineData(Stone.Black, EndReason.Disconnect, "B+F")]
    [InlineData(Stone.Empty, EndReason.Void, "Void")]
    public void 各種結果的寫法(Stone winner, EndReason reason, string expected) =>
        Assert.Equal(expected, SgfWriter.FormatResult(new MatchResult(winner, reason)));
}
