namespace GoRoom.Engine;

/// <summary>時限：基本時間用完後，進入 <see cref="Periods"/> 次、每次 <see cref="Period"/> 的讀秒。</summary>
public sealed record TimeSettings(TimeSpan Main, int Periods, TimeSpan Period);

/// <summary>
/// 一方在回合開始時的時間存量。回合內不逐秒扣減，而是在結算時依經過時間一次算出，
/// 因此結果不受計時器誤差影響。
/// </summary>
public readonly record struct PlayerClock(TimeSpan Main, int Periods)
{
    public bool IsExpired => Main <= TimeSpan.Zero && Periods <= 0;

    public static PlayerClock Full(TimeSettings settings) => new(settings.Main, settings.Periods);

    /// <summary>從回合開始到超時的總時間。</summary>
    public TimeSpan Budget(TimeSpan period) => Main + Periods * period;

    /// <summary>
    /// 使用 <paramref name="elapsed"/> 後的存量。剛好用完一次讀秒即扣一次；
    /// 未滿一次的部分捨棄，等同在時限內落子後該次讀秒重新計算。
    /// </summary>
    public PlayerClock After(TimeSpan elapsed, TimeSpan period)
    {
        if (elapsed < Main)
        {
            return this with { Main = Main - elapsed };
        }

        var usedPeriods = (elapsed - Main).Ticks / period.Ticks;
        return new PlayerClock(TimeSpan.Zero, (int)Math.Max(0, Periods - usedPeriods));
    }

    /// <summary>使用 <paramref name="elapsed"/> 後，畫面上應顯示的時間。</summary>
    public ClockReading Read(TimeSpan elapsed, TimeSpan period)
    {
        var after = After(elapsed, period);
        if (after.IsExpired)
        {
            return new ClockReading(TimeSpan.Zero, 0, TimeSpan.Zero);
        }

        var overflow = elapsed - Main;
        var periodLeft = overflow <= TimeSpan.Zero
            ? period
            : TimeSpan.FromTicks(period.Ticks - overflow.Ticks % period.Ticks);
        return new ClockReading(after.Main, after.Periods, periodLeft);
    }
}

/// <summary>某一刻的棋鐘讀數：基本時間、剩餘讀秒次數（含當次）、當次讀秒剩餘時間。</summary>
public sealed record ClockReading(TimeSpan Main, int Periods, TimeSpan PeriodLeft);
