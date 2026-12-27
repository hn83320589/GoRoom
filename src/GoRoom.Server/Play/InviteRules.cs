using GoRoom.Contracts;
using GoRoom.Engine;

namespace GoRoom.Server.Play;

/// <summary>約局條件的檢查，以及轉換成對局設定。</summary>
public static class InviteRules
{
    private static readonly int[] BoardSizes = [9, 13, 19];

    /// <summary>條件不符時回傳說明，否則為 null。</summary>
    public static string? Validate(InviteOptions? options)
    {
        // 內容來自用戶端的 JSON，型別上不可為 null 的欄位仍可能沒有給值。
        if (options?.Time is null || !Enum.IsDefined(options.Color))
        {
            return "約局條件不完整或不正確";
        }

        if (!BoardSizes.Contains(options.BoardSize))
        {
            return "棋盤只能選 9、13 或 19 路";
        }

        if (options.Handicap != 0)
        {
            if (options.BoardSize != Handicap.BoardSize)
            {
                return "讓子只適用於 19 路";
            }

            if (options.Handicap is < Handicap.Min or > Handicap.Max)
            {
                return "讓子數必須是 2 到 9 子";
            }

            if (options.Color == ColorChoice.Random)
            {
                return "讓子局必須指定由誰執黑";
            }
        }

        return options.Time switch
        {
            { MainSeconds: < 0 or > 180 * 60 } => "基本時間必須在 0 到 180 分鐘之間",
            { Periods: < 1 or > 10 } => "讀秒次數必須在 1 到 10 次之間",
            { PeriodSeconds: < 10 or > 120 } => "每次讀秒必須在 10 到 120 秒之間",
            _ => null,
        };
    }

    public static MatchSettings ToSettings(InviteOptions options) => new(
        options.BoardSize,
        options.Handicap,
        new TimeSettings(
            TimeSpan.FromSeconds(options.Time.MainSeconds),
            options.Time.Periods,
            TimeSpan.FromSeconds(options.Time.PeriodSeconds)));
}
