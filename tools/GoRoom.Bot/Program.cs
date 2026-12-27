using System.Diagnostics;
using GoRoom.Bot;

const string Password = "bot-password";

BotOptions options;
try
{
    options = BotOptions.Parse(args);
}
catch (Exception exception) when (exception is ArgumentException or FormatException)
{
    Console.Error.WriteLine(exception.Message);
    Console.Error.WriteLine(BotOptions.Usage);
    return 2;
}

using var timeout = new CancellationTokenSource(options.Timeout);
var stats = new BotStats();
var bots = Enumerable.Range(1, options.Games * 2)
    .Select(number => new BotPlayer(options, $"bot{number:000}", Password, new Random(options.Seed * 1_000 + number), stats))
    .ToArray();

Console.WriteLine($"{options.Games} 盤 {options.BoardSize} 路對局，斷線機率 {options.DropRate:P0}，每手思考 0 到 {options.ThinkMs} 毫秒");
await Task.WhenAll(bots.Select(bot => bot.LoginAsync(timeout.Token)));

var startedAt = Stopwatch.GetTimestamp();
var completed = 0;
var mismatches = 0;
await Task.WhenAll(bots.Chunk(2).Select(pair => RunGameAsync(pair[0], pair[1])));
var elapsed = Stopwatch.GetElapsedTime(startedAt);

foreach (var bot in bots)
{
    await bot.DisposeAsync();
}

Console.WriteLine($"""

    完成局數        {completed} / {options.Games}
    錯誤數          {stats.Errors.Count}
    盤面一致        {(mismatches == 0 && completed == options.Games ? "是" : $"否（{mismatches} 盤不一致）")}
    總手數          {stats.Acknowledged.Count}
    斷線重連        {stats.Reconnects} 次（其中送出後斷線並重送 {stats.Resends} 次）
    耗時            {elapsed.TotalSeconds:F1} 秒
    落子延遲（送出到收到回應）    中位數 {BotStats.Percentile(stats.Acknowledged, 0.5):F1} ms   P95 {BotStats.Percentile(stats.Acknowledged, 0.95):F1} ms
    落子延遲（送出到對手收到）    中位數 {BotStats.Percentile(stats.Delivered, 0.5):F1} ms   P95 {BotStats.Percentile(stats.Delivered, 0.95):F1} ms
    """);

foreach (var error in stats.Errors.Take(20))
{
    Console.Error.WriteLine($"  錯誤：{error}");
}

return completed == options.Games && mismatches == 0 && stats.Errors.Count == 0 ? 0 : 1;

async Task RunGameAsync(BotPlayer first, BotPlayer second)
{
    try
    {
        await first.InviteAsync(second, timeout.Token);
        await second.AcceptAsync(timeout.Token);
        var differences = await Task.WhenAll(first.PlayGameAsync(timeout.Token), second.PlayGameAsync(timeout.Token));
        Interlocked.Increment(ref completed);
        if (differences.FirstOrDefault(difference => difference is not null) is { } difference)
        {
            Interlocked.Increment(ref mismatches);
            stats.AddError($"{first.UserName} 對 {second.UserName}：{difference}");
        }
    }
    catch (Exception exception)
    {
        stats.AddError($"{first.UserName} 對 {second.UserName}：{exception.Message}");
    }
}
