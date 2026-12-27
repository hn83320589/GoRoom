using System.Diagnostics.CodeAnalysis;

namespace GoRoom.Server.Auth;

/// <summary>
/// 限制同一帳號的登入嘗試次數。不存在的帳號也一樣計算，否則會不會被擋就透露了帳號是否存在。
/// 只存在記憶體中，伺服器重新啟動後重新計算。
/// </summary>
public sealed class LoginThrottle(TimeProvider time)
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Attempts> _attempts = [];
    private long _cleanedAt = time.GetTimestamp();

    /// <summary>
    /// 驗證密碼之前呼叫。先計入一次，成功後再由 <see cref="Reset"/> 清除，
    /// 同時送來的大量嘗試才不會在結果出來之前全部通過。
    /// </summary>
    /// <param name="userName">嘗試登入的帳號。</param>
    /// <param name="retryAfter">被拒絕時，還要等多久才能再試。</param>
    public bool TryBegin(string userName, [NotNullWhen(false)] out TimeSpan? retryAfter)
    {
        lock (_lock)
        {
            RemoveExpired();
            var current = _attempts.TryGetValue(userName, out var found) && Remaining(found) > TimeSpan.Zero
                ? found
                : new Attempts(0, time.GetTimestamp());
            if (current.Count >= MaxFailures)
            {
                retryAfter = Remaining(current);
                return false;
            }

            _attempts[userName] = current with { Count = current.Count + 1 };
            retryAfter = null;
            return true;
        }
    }

    public void Reset(string userName)
    {
        lock (_lock)
        {
            _attempts.Remove(userName);
        }
    }

    private TimeSpan Remaining(Attempts attempts) => Window - time.GetElapsedTime(attempts.StartedAt);

    /// <summary>定期清除過期的紀錄，避免有人以大量不存在的帳號占用記憶體。</summary>
    private void RemoveExpired()
    {
        if (time.GetElapsedTime(_cleanedAt) < Window)
        {
            return;
        }

        _cleanedAt = time.GetTimestamp();
        foreach (var (userName, attempts) in _attempts)
        {
            if (Remaining(attempts) <= TimeSpan.Zero)
            {
                _attempts.Remove(userName);
            }
        }
    }

    private readonly record struct Attempts(int Count, long StartedAt);
}
