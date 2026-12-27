using GoRoom.Contracts;
using GoRoom.Engine;
using GoRoom.Server.Data;
using Microsoft.AspNetCore.SignalR;

namespace GoRoom.Server.Play;

/// <summary>所有進行中的對局，以及每位社員目前在哪一盤。</summary>
public sealed class GameRegistry(
    GameStore store,
    IHubContext<GoHub, IGoClient> hub,
    PresenceTracker presence,
    LobbyNotifier lobby,
    TimeProvider time,
    ILogger<GameRoom> logger)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, GameRoom> _rooms = [];
    private readonly Dictionary<int, GameRoom> _byPlayer = [];

    public GameRoom? Find(Guid gameId)
    {
        lock (_lock)
        {
            return _rooms.GetValueOrDefault(gameId);
        }
    }

    public GameRoom? FindByPlayer(int userId)
    {
        lock (_lock)
        {
            return _byPlayer.GetValueOrDefault(userId);
        }
    }

    public IReadOnlyList<GameRoom> All()
    {
        lock (_lock)
        {
            return [.. _rooms.Values];
        }
    }

    /// <summary>建立對局。呼叫端必須先確認雙方都沒有進行中的對局。</summary>
    public async Task<GameRoom> CreateAsync(PlayerDto black, PlayerDto white, MatchSettings settings)
    {
        var id = Guid.NewGuid();
        var state = new Match(settings, time).Export();
        await store.CreateAsync(id, black.Id, white.Id, state);

        var room = Add(GameMapping.ToInfo(id, black, white, settings), state, []);

        // 建立期間可能有人剛好斷線，以目前連線狀況校正。
        await room.SyncPresenceAsync();
        return room;
    }

    /// <summary>
    /// 伺服器啟動時載入進行中的對局。這時沒有任何人連線，所以雙方都從斷線開始，
    /// 並接續停機前已累計的斷線時間。
    /// </summary>
    public async Task RestoreAsync()
    {
        foreach (var game in await store.LoadActiveAsync())
        {
            var state = game.State with
            {
                BlackDisconnected = game.State.BlackDisconnected ?? TimeSpan.Zero,
                WhiteDisconnected = game.State.WhiteDisconnected ?? TimeSpan.Zero,
            };
            Add(GameMapping.ToInfo(game.Id, game.Black.ToDto(), game.White.ToDto(), state.Settings), state, game.Requests);
        }
    }

    public async Task CheckpointAsync(bool freeze = false)
    {
        var checkpoints = new List<TimeCheckpoint>();
        foreach (var room in All())
        {
            if (await room.CaptureTimeAsync(freeze) is { } checkpoint)
            {
                checkpoints.Add(checkpoint);
            }
        }

        if (checkpoints.Count > 0)
        {
            await store.CheckpointAsync(checkpoints);
        }
    }

    private GameRoom Add(GameInfo info, MatchState state, IEnumerable<RequestKey> processed)
    {
        var room = new GameRoom(info, state, processed, store, hub, presence, time, Remove, logger);
        lock (_lock)
        {
            _rooms.Add(info.Id, room);
            _byPlayer.Add(info.Black.Id, room);
            _byPlayer.Add(info.White.Id, room);
        }

        return room;
    }

    private void Remove(GameRoom room)
    {
        lock (_lock)
        {
            _rooms.Remove(room.Info.Id);
            _byPlayer.Remove(room.Info.Black.Id);
            _byPlayer.Remove(room.Info.White.Id);
        }

        lobby.MarkChanged();
    }
}
