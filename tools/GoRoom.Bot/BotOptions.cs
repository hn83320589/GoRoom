using System.Globalization;

namespace GoRoom.Bot;

public sealed record BotOptions(
    Uri Url,
    int Games,
    double DropRate,
    int BoardSize,
    int ThinkMs,
    int Seed,
    TimeSpan Timeout)
{
    public const string Usage = """
        用法：dotnet run --project tools/GoRoom.Bot -- [選項]
          --url <網址>       伺服器位址，預設 http://localhost:5080
          --games <盤數>     同時進行的盤數，預設 50（需要兩倍的機器人帳號）
          --drop <機率>      每次輪到自己時斷線重連的機率，0 到 1，預設 0.1
          --size <路數>      9、13 或 19，預設 9
          --think <毫秒>     每手最長思考時間，實際為 0 到此值的隨機值，預設 200
          --seed <整數>      亂數種子，預設 1
          --timeout <秒>     整體時限，預設 300
        """;

    public static BotOptions Parse(string[] args)
    {
        var values = new Dictionary<string, string>();
        for (var i = 0; i < args.Length; i += 2)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
            {
                throw new ArgumentException($"無法解析的參數：{args[i]}");
            }

            values[args[i][2..]] = args[i + 1];
        }

        var options = new BotOptions(
            new Uri(Take("url", "http://localhost:5080")),
            int.Parse(Take("games", "50"), CultureInfo.InvariantCulture),
            double.Parse(Take("drop", "0.1"), CultureInfo.InvariantCulture),
            int.Parse(Take("size", "9"), CultureInfo.InvariantCulture),
            int.Parse(Take("think", "200"), CultureInfo.InvariantCulture),
            int.Parse(Take("seed", "1"), CultureInfo.InvariantCulture),
            TimeSpan.FromSeconds(int.Parse(Take("timeout", "300"), CultureInfo.InvariantCulture)));

        if (values.Count > 0)
        {
            throw new ArgumentException($"未知的參數：--{values.Keys.First()}");
        }

        if (options.Games < 1 || options.DropRate is < 0 or > 1 || options.ThinkMs < 0)
        {
            throw new ArgumentException("--games 必須大於 0，--drop 必須在 0 到 1 之間，--think 不可為負。");
        }

        return options;

        string Take(string name, string fallback) => values.Remove(name, out var value) ? value : fallback;
    }
}
