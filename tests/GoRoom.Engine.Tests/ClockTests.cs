using GoRoom.Engine;

namespace GoRoom.Engine.Tests;

/// <summary>時限一律為 1 分鐘加 3 次 30 秒。</summary>
public class ClockTests
{
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(30);
    private static readonly PlayerClock Full = new(TimeSpan.FromSeconds(60), 3);

    [Theory]
    [InlineData(0, 60, 3)]
    [InlineData(59.999, 0.001, 3)]
    [InlineData(60, 0, 3)]
    [InlineData(89.999, 0, 3)]
    [InlineData(90, 0, 2)]
    [InlineData(119, 0, 2)]
    [InlineData(120, 0, 1)]
    [InlineData(149.999, 0, 1)]
    [InlineData(150, 0, 0)]
    [InlineData(9999, 0, 0)]
    public void 一手耗時後的存量(double elapsed, double main, int periods)
    {
        var clock = Full.After(TimeSpan.FromSeconds(elapsed), Period);

        Assert.Equal(new PlayerClock(TimeSpan.FromSeconds(main), periods), clock);
        Assert.Equal(elapsed >= 150, clock.IsExpired);
    }

    [Fact]
    public void 讀秒內落子不扣次數()
    {
        var clock = Full.After(TimeSpan.FromSeconds(60), Period);
        for (var i = 0; i < 10; i++)
        {
            clock = clock.After(TimeSpan.FromSeconds(29.999), Period);
        }

        Assert.Equal(3, clock.Periods);
    }

    [Theory]
    [InlineData(10, 50, 3, 30)]
    [InlineData(70, 0, 3, 20)]
    [InlineData(119, 0, 2, 1)]
    [InlineData(120, 0, 1, 30)]
    [InlineData(150, 0, 0, 0)]
    public void 回合中的顯示時間(double elapsed, double main, int periods, double periodLeft)
    {
        var reading = Full.Read(TimeSpan.FromSeconds(elapsed), Period);

        Assert.Equal(
            new ClockReading(TimeSpan.FromSeconds(main), periods, TimeSpan.FromSeconds(periodLeft)),
            reading);
    }
}
