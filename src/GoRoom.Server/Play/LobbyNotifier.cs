using GoRoom.Contracts;
using Microsoft.AspNetCore.SignalR;

namespace GoRoom.Server.Play;

/// <summary>
/// 通知正在看大廳的人名單有變動。第一次變動立即送出，之後的合併成每 250 毫秒最多一次，
/// 避免多人同時重連時產生大量重複推送。
/// </summary>
public sealed class LobbyNotifier : IDisposable
{
    public const string Group = "lobby";

    private static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(250);

    private readonly Lock _lock = new();
    private readonly IServiceProvider _services;
    private readonly IHubContext<GoHub, IGoClient> _hub;
    private readonly Outbox _outbox;
    private readonly ITimer _timer;
    private bool _coolingDown;
    private bool _changedDuringCooldown;

    // GameRegistry 也依賴本類別，因此大廳內容在送出時才向容器取得，避免循環相依。
    public LobbyNotifier(
        IServiceProvider services,
        IHubContext<GoHub, IGoClient> hub,
        TimeProvider time,
        ILogger<LobbyNotifier> logger)
    {
        _services = services;
        _hub = hub;
        _outbox = new Outbox(logger);
        _timer = time.CreateTimer(_ => OnCooldownEnded(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void MarkChanged()
    {
        lock (_lock)
        {
            if (_coolingDown)
            {
                _changedDuringCooldown = true;
                return;
            }

            Send();
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
        _outbox.Complete();
    }

    private void OnCooldownEnded()
    {
        lock (_lock)
        {
            _coolingDown = false;
            if (_changedDuringCooldown)
            {
                _changedDuringCooldown = false;
                Send();
            }
        }
    }

    private void Send()
    {
        _coolingDown = true;
        _timer.Change(MinInterval, Timeout.InfiniteTimeSpan);
        _outbox.Post(() =>
        {
            var lobby = _services.GetRequiredService<LobbyService>().GetSnapshot();
            return _hub.Clients.Group(Group).LobbyChanged(lobby);
        });
    }
}
