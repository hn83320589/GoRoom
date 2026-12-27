using GoRoom.Contracts;
using GoRoom.Engine;
using GoRoom.Server.Data;
using GoRoom.Server.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GoRoom.Server.Tests;

public class ConnectionTests
{
    [Fact]
    public async Task 斷線2分59秒後重連可以繼續()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        await white.DisposeAsync();
        await black.WaitForStateAsync(state => !state.White.Connected);

        server.Time.Advance(TimeSpan.FromSeconds(179));
        var tablet = await server.ConnectAsync("chen");
        await black.WaitForStateAsync(state => state.White.Connected);
        server.Time.Advance(TimeSpan.FromSeconds(179));

        await black.JoinAsync(gameId);
        await black.PlayAsync(gameId, 40);
        await tablet.JoinAsync(gameId);
        await tablet.PlayAsync(gameId, 41);
    }

    [Fact]
    public async Task 連續斷線滿3分鐘判負()
    {
        await using var server = GoServer.Start();
        var (black, white, _) = await server.StartGameAsync();
        await white.DisposeAsync();
        await black.WaitForStateAsync(state => !state.White.Connected);

        server.Time.Advance(TimeSpan.FromSeconds(179.9));
        Assert.Null(black.State.Result);
        server.Time.Advance(TimeSpan.FromSeconds(0.1));

        Assert.Equal(
            new ResultDto(Stone.Black, EndReason.Disconnect, null, null, null),
            await black.WaitForResultAsync());
    }

    [Fact]
    public async Task 斷線期間棋鐘照走()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        await black.DisposeAsync();
        await white.WaitForStateAsync(state => !state.Black.Connected);
        server.Time.Advance(TimeSpan.FromSeconds(100));

        var again = await server.ConnectAsync("lin");
        var snapshot = await again.JoinAsync(gameId);

        Assert.Equal(3_500_000, snapshot.State.Black.Clock.MainMs);
    }

    [Fact]
    public async Task 還有另一個裝置在線時不算斷線()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        var tablet = await server.ConnectAsync("lin");
        await tablet.JoinAsync(gameId);

        await black.DisposeAsync();
        server.Time.Advance(TimeSpan.FromMinutes(5));

        await tablet.PlayAsync(gameId, 40);
        await white.WaitUntilAsync(() => white.Moves.Count == 1);
        Assert.DoesNotContain(white.Received<GameEvent>(), change => !change.State.Black.Connected);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 重連當下保存失敗仍會補記為在線(bool moveBeforeRetry)
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        await white.DisposeAsync();
        await black.WaitForStateAsync(state => !state.White.Connected);

        server.StorageBroken = true;
        var again = await server.ConnectAsync("chen");
        Assert.Equal(1, server.FailedSaves);
        server.StorageBroken = false;
        if (moveBeforeRetry)
        {
            // 重試之前就有人成功落子，不可因此取消重試。
            await black.PlayAsync(gameId, 40);
        }

        server.Time.Advance(TimeSpan.FromSeconds(1));
        await black.WaitForStateAsync(state => state.White.Connected);
        server.Time.Advance(TimeSpan.FromMinutes(4));

        Assert.Null((await again.JoinAsync(gameId)).State.Result);
    }

    [Fact]
    public async Task 斷線當下保存失敗仍會補記並判負()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();

        server.StorageBroken = true;
        await white.DisposeAsync();
        for (var attempt = 0; attempt < 500 && server.FailedSaves == 0; attempt++)
        {
            await Task.Delay(10);
        }

        // 讀取快照會等到失敗的操作處理完畢。
        Assert.True((await black.JoinAsync(gameId)).State.White.Connected);
        server.StorageBroken = false;

        server.Time.Advance(TimeSpan.FromSeconds(1));
        await black.WaitForStateAsync(state => !state.White.Connected);
        server.Time.Advance(TimeSpan.FromMinutes(3));

        Assert.Equal(
            new ResultDto(Stone.Black, EndReason.Disconnect, null, null, null),
            await black.WaitForResultAsync());
    }

    [Fact]
    public async Task 正常重啟後盤面手順與剩餘時間正確()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        await PlayKoAsync(server, black, white, gameId);
        server.Time.Advance(TimeSpan.FromSeconds(7.5));
        await WaitForCheckpointAsync(server, gameId, TimeSpan.FromSeconds(6.5));

        // 這 0.4 秒沒有跨過下一次每秒紀錄，只有關閉當下的保存才會記到。
        server.Time.Advance(TimeSpan.FromSeconds(0.4));
        var before = await white.JoinAsync(gameId);

        await server.RestartAsync(downtime: TimeSpan.FromHours(8));

        var blackAgain = await server.ConnectAsync("lin");
        var whiteAgain = await server.ConnectAsync("chen");
        var after = await whiteAgain.JoinAsync(gameId);
        Assert.Equal(gameId, (await whiteAgain.InvokeAsync<SessionDto>("GetSession")).ActiveGameId);
        Assert.Equal(before.Moves.Select(m => (m.Number, m.Color, m.Point)), after.Moves.Select(m => (m.Number, m.Color, m.Point)));
        Assert.Equal(before.State.Black.Clock, after.State.Black.Clock);
        Assert.Equal(before.State.White.Clock, after.State.White.Clock);
        Assert.Equal(1, after.State.Black.Captures);
        Assert.Null(after.State.Result);

        // 全局同形的歷史也必須還原。
        await whiteAgain.FailAsync("Superko", "Play", gameId, Guid.NewGuid(), after.State.TurnId, 10);
        await whiteAgain.PlayAsync(gameId, 60);
        await blackAgain.JoinAsync(gameId);
        await blackAgain.PlayAsync(gameId, 61);
    }

    [Fact]
    public async Task 強制終止後最多只差一秒()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        await black.PlayAsync(gameId, 40);
        await white.SyncWithAsync(black);
        server.Time.Advance(TimeSpan.FromSeconds(30.4));
        await WaitForCheckpointAsync(server, gameId, TimeSpan.FromSeconds(29.4));

        await using var recovered = server.CloneAsIfCrashed(downtime: TimeSpan.FromHours(1));
        var again = await recovered.ConnectAsync("chen");
        var snapshot = await again.JoinAsync(gameId);

        Assert.Equal(40, Assert.Single(snapshot.Moves).Point);
        Assert.InRange(snapshot.State.White.Clock.MainMs, 3_569_600, 3_570_600);
    }

    [Fact]
    public async Task 重啟後斷線時間接續停機前的累計()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        await white.DisposeAsync();
        await black.WaitForStateAsync(state => !state.White.Connected);
        server.Time.Advance(TimeSpan.FromSeconds(100));

        await server.RestartAsync(downtime: TimeSpan.FromHours(1));
        var again = await server.ConnectAsync("lin");
        await again.JoinAsync(gameId);

        server.Time.Advance(TimeSpan.FromSeconds(79.9));
        Assert.Null(again.State.Result);
        server.Time.Advance(TimeSpan.FromSeconds(0.1));

        Assert.Equal(EndReason.Disconnect, (await again.WaitForResultAsync()).Reason);
        Assert.Equal(Stone.Black, again.State.Result!.Winner);
    }

    [Fact]
    public async Task 重啟後雙方都沒回來為無勝負()
    {
        await using var server = GoServer.Start();
        var (_, _, gameId) = await server.StartGameAsync();
        await server.RestartAsync(downtime: TimeSpan.FromHours(1));
        var watcher = await server.ConnectAsync("wang");
        await watcher.JoinAsync(gameId);

        server.Time.Advance(TimeSpan.FromMinutes(3));

        Assert.Equal(
            new ResultDto(Stone.Empty, EndReason.Void, null, null, null),
            await watcher.WaitForResultAsync());
    }

    [Fact]
    public async Task 重啟後才抵達的重送不會重複落子()
    {
        await using var server = GoServer.Start();
        var (black, _, gameId) = await server.StartGameAsync();
        var request = Guid.NewGuid();
        await black.OkAsync("Play", gameId, request, 0L, 40);

        await server.RestartAsync(downtime: TimeSpan.FromMinutes(1));
        var again = await server.ConnectAsync("lin");
        await again.OkAsync("Play", gameId, request, 0L, 40);

        Assert.Single((await again.JoinAsync(gameId)).Moves);
    }

    [Fact]
    public async Task 重啟後點目狀態保留()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        await black.PlayAsync(gameId, 40);
        await white.SyncWithAsync(black);
        await white.PassAsync(gameId);
        await black.SyncWithAsync(white);
        await black.PassAsync(gameId);
        await black.OkAsync("MarkDead", gameId, Guid.NewGuid(), 40, true);

        await server.RestartAsync(downtime: TimeSpan.FromHours(1));
        var again = await server.ConnectAsync("chen");
        var state = (await again.JoinAsync(gameId)).State;

        Assert.Equal(MatchPhase.Scoring, state.Phase);
        Assert.Equal([40], state.DeadStones);
    }

    /// <summary>下出單劫，最後由黑方提劫；白方立即回提的點為 10。每手間隔 3 秒。</summary>
    private static async Task PlayKoAsync(GoServer server, GoClient black, GoClient white, Guid gameId)
    {
        int[] points = [1, 2, 9, 12, 19, 20, 80, 10, 11];
        for (var i = 0; i < points.Length; i++)
        {
            var (player, other) = i % 2 == 0 ? (black, white) : (white, black);
            server.Time.Advance(TimeSpan.FromSeconds(3));
            await player.PlayAsync(gameId, points[i]);
            await other.SyncWithAsync(player);
        }
    }

    /// <summary>每秒紀錄在背景寫入，等它實際寫進資料庫。</summary>
    private static async Task WaitForCheckpointAsync(GoServer server, Guid gameId, TimeSpan atLeast)
    {
        var contexts = server.Services.GetRequiredService<IDbContextFactory<GoRoomDbContext>>();
        for (var attempt = 0; attempt < 500; attempt++)
        {
            await using var db = await contexts.CreateDbContextAsync();
            if ((await db.Games.SingleAsync(game => game.Id == gameId)).TurnElapsed >= atLeast)
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.Fail("沒有等到每秒紀錄。");
    }
}
