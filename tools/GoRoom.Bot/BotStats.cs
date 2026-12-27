using System.Collections.Concurrent;
using System.Diagnostics;

namespace GoRoom.Bot;

/// <summary>所有機器人共用的統計。</summary>
public sealed class BotStats
{
    private readonly ConcurrentDictionary<(Guid GameId, int Number), long> _sentAt = new();
    private readonly ConcurrentBag<double> _acknowledged = [];
    private readonly ConcurrentBag<double> _delivered = [];
    private readonly ConcurrentQueue<string> _errors = new();
    private int _reconnects;
    private int _resends;

    public int Reconnects => _reconnects;

    public int Resends => _resends;

    public IReadOnlyCollection<string> Errors => _errors;

    /// <summary>送出到自己收到伺服器回應。</summary>
    public IReadOnlyCollection<double> Acknowledged => _acknowledged;

    /// <summary>送出到對手收到這一手的推送。</summary>
    public IReadOnlyCollection<double> Delivered => _delivered;

    public void AddError(string message) => _errors.Enqueue(message);

    public void AddReconnect() => Interlocked.Increment(ref _reconnects);

    public void AddResend() => Interlocked.Increment(ref _resends);

    public void MarkSent(Guid gameId, int moveNumber) =>
        _sentAt.TryAdd((gameId, moveNumber), Stopwatch.GetTimestamp());

    public void MarkAcknowledged(long startedAt) =>
        _acknowledged.Add(Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds);

    public void MarkDelivered(Guid gameId, int moveNumber)
    {
        if (_sentAt.TryGetValue((gameId, moveNumber), out var sentAt))
        {
            _delivered.Add(Stopwatch.GetElapsedTime(sentAt).TotalMilliseconds);
        }
    }

    public static double Percentile(IReadOnlyCollection<double> samples, double percentile)
    {
        if (samples.Count == 0)
        {
            return double.NaN;
        }

        var sorted = samples.Order().ToArray();
        return sorted[Math.Clamp((int)Math.Ceiling(percentile * sorted.Length) - 1, 0, sorted.Length - 1)];
    }
}
