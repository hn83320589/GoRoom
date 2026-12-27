namespace GoRoom.Server.Play;

/// <summary>
/// 記錄每位使用者目前的連線。同一帳號可同時使用多個裝置，全部連線都中斷才算離線。
/// </summary>
public sealed class PresenceTracker
{
    private readonly Lock _lock = new();
    private readonly Dictionary<int, HashSet<string>> _connections = [];

    public void Connect(int userId, string connectionId)
    {
        lock (_lock)
        {
            if (!_connections.TryGetValue(userId, out var connections))
            {
                _connections[userId] = connections = [];
            }

            connections.Add(connectionId);
        }
    }

    public void Disconnect(int userId, string connectionId)
    {
        lock (_lock)
        {
            if (_connections.TryGetValue(userId, out var connections)
                && connections.Remove(connectionId)
                && connections.Count == 0)
            {
                _connections.Remove(userId);
            }
        }
    }

    public bool IsOnline(int userId)
    {
        lock (_lock)
        {
            return _connections.ContainsKey(userId);
        }
    }
}
