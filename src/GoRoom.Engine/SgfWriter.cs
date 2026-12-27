using System.Globalization;
using System.Text;

namespace GoRoom.Engine;

public sealed record SgfRecord(
    string BlackName,
    string WhiteName,
    DateOnly Date,
    MatchSettings Settings,
    IReadOnlyList<Move> Moves,
    MatchResult? Result);

/// <summary>輸出 SGF FF[4] 棋譜。</summary>
public static class SgfWriter
{
    public static string Write(SgfRecord record)
    {
        var settings = record.Settings;
        var size = settings.BoardSize;
        var sgf = new StringBuilder("(;GM[1]FF[4]CA[UTF-8]AP[GoRoom:1.0]");

        Append("SZ", size.ToString(CultureInfo.InvariantCulture));
        Append("RU", "Chinese");
        Append("KM", settings.Komi.ToString(CultureInfo.InvariantCulture));
        Append("PB", Escape(record.BlackName));
        Append("PW", Escape(record.WhiteName));
        Append("DT", record.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Append("TM", ((long)settings.Time.Main.TotalSeconds).ToString(CultureInfo.InvariantCulture));
        Append("OT", $"{settings.Time.Periods}x{(long)settings.Time.Period.TotalSeconds} byo-yomi");
        if (record.Result is { } result)
        {
            Append("RE", FormatResult(result));
        }

        if (settings.Handicap > 0)
        {
            Append("HA", settings.Handicap.ToString(CultureInfo.InvariantCulture));
            sgf.Append("AB");
            foreach (var stone in Handicap.StonesFor(settings.Handicap))
            {
                sgf.Append('[').Append(Coordinate(stone, size)).Append(']');
            }

            Append("PL", "W");
        }

        foreach (var move in record.Moves)
        {
            sgf.Append('\n').Append(move.Color == Stone.Black ? ";B[" : ";W[");
            if (move.Point is { } point)
            {
                sgf.Append(Coordinate(point, size));
            }

            sgf.Append(']');
        }

        return sgf.Append(")\n").ToString();

        void Append(string property, string value) => sgf.Append(property).Append('[').Append(value).Append(']');
    }

    /// <summary>
    /// SimpleText 跳脫：反斜線與右中括號前加反斜線，換行與其他控制字元改為空白。
    /// </summary>
    public static string Escape(string text)
    {
        var escaped = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (character is '\\' or ']')
            {
                escaped.Append('\\');
            }

            escaped.Append(char.IsControl(character) ? ' ' : character);
        }

        return escaped.ToString();
    }

    public static string FormatResult(MatchResult result)
    {
        if (result.Reason == EndReason.Void)
        {
            return "Void";
        }

        var winner = result.Winner == Stone.Black ? "B" : "W";
        return result.Reason switch
        {
            EndReason.Score => $"{winner}+{result.Margin?.ToString(CultureInfo.InvariantCulture)}",
            EndReason.Resignation => $"{winner}+R",
            EndReason.Timeout => $"{winner}+T",
            EndReason.Disconnect => $"{winner}+F",
            _ => throw new ArgumentOutOfRangeException(nameof(result), result.Reason, null),
        };
    }

    private static string Coordinate(int point, int size) =>
        $"{(char)('a' + point % size)}{(char)('a' + point / size)}";
}
