using System.Threading.Channels;

namespace GoRoom.Server.Play;

/// <summary>
/// 依序送出推送訊息的佇列。送出在鎖之外進行，網路緩慢的接收者不會卡住對局處理。
/// </summary>
public sealed class Outbox
{
    private readonly Channel<Func<Task>> _messages =
        Channel.CreateUnbounded<Func<Task>>(new UnboundedChannelOptions { SingleReader = true });

    private readonly ILogger _logger;

    public Outbox(ILogger logger)
    {
        _logger = logger;
        _ = Task.Run(SendAllAsync);
    }

    public void Post(Func<Task> send) => _messages.Writer.TryWrite(send);

    /// <summary>不再接受新訊息；已排入的仍會送完。</summary>
    public void Complete() => _messages.Writer.TryComplete();

    private async Task SendAllAsync()
    {
        await foreach (var send in _messages.Reader.ReadAllAsync())
        {
            try
            {
                await send();
            }
            catch (Exception exception)
            {
                // 單一訊息失敗不可中斷後續推送；用戶端會由版本跳號發現並重新取得快照。
                _logger.LogError(exception, "推送訊息失敗。");
            }
        }
    }
}
