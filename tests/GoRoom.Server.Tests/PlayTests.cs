using GoRoom.Contracts;
using GoRoom.Engine;
using GoRoom.Server.Tests.Support;

namespace GoRoom.Server.Tests;

public class PlayTests
{
    [Fact]
    public async Task 從落子到點目完成一盤對局()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();

        // 黑佔第 4 直行，白佔第 5 直行。
        for (var y = 0; y < 9; y++)
        {
            await black.PlayAsync(gameId, y * 9 + 3);
            await white.SyncWithAsync(black);
            await white.PlayAsync(gameId, y * 9 + 4);
            await black.SyncWithAsync(white);
        }

        await black.PassAsync(gameId);
        await white.SyncWithAsync(black);
        await white.PassAsync(gameId);
        await black.WaitForStateAsync(state => state.Phase == MatchPhase.Scoring);

        await black.OkAsync("ConfirmScore", gameId, Guid.NewGuid(), black.State.MarksVersion);
        await white.OkAsync("ConfirmScore", gameId, Guid.NewGuid(), white.State.MarksVersion);

        // 黑 36 點、白 45 點，加貼目 7.5，白勝 16.5 目。
        var expected = new ResultDto(Stone.White, EndReason.Score, 16.5m, 36, 45);
        Assert.Equal(expected, await black.WaitForResultAsync());
        Assert.Equal(expected, await white.WaitForResultAsync());
        Assert.False(black.SawGap || white.SawGap);
    }

    [Fact]
    public async Task 相同請求重送三次只落子一次()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        var request = Guid.NewGuid();

        for (var i = 0; i < 3; i++)
        {
            await black.OkAsync("Play", gameId, request, 0L, 40);
        }

        var snapshot = await white.JoinAsync(gameId);
        Assert.Equal(40, Assert.Single(snapshot.Moves).Point);
        Assert.Equal(Stone.White, snapshot.State.ToPlay);
    }

    [Fact]
    public async Task 相同請求同時送達也只落子一次()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        var phone = await server.ConnectAsync("lin");
        var request = Guid.NewGuid();

        var results = await Task.WhenAll(
            black.SendAsync("Play", gameId, request, 0L, 40),
            phone.SendAsync("Play", gameId, request, 0L, 40),
            black.SendAsync("Play", gameId, request, 0L, 40));

        Assert.All(results, result => Assert.True(result.Ok));
        Assert.Single((await white.JoinAsync(gameId)).Moves);
    }

    [Fact]
    public async Task 悔棋成立後才抵達的重送不會再次落子()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        var request = Guid.NewGuid();
        await black.OkAsync("Play", gameId, request, 0L, 40);
        await black.OkAsync("RequestUndo", gameId, Guid.NewGuid());
        await white.OkAsync("RespondUndo", gameId, Guid.NewGuid(), true);

        await black.OkAsync("Play", gameId, request, 0L, 40);

        Assert.Empty((await white.JoinAsync(gameId)).Moves);
    }

    [Fact]
    public async Task 非輪到的一方與觀戰者的落子都被拒絕()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        var watcher = await server.ConnectAsync("wang");
        await watcher.JoinAsync(gameId);

        await white.FailAsync("NotYourTurn", "Play", gameId, Guid.NewGuid(), 0L, 40);
        await watcher.FailAsync("NotAPlayer", "Play", gameId, Guid.NewGuid(), 0L, 40);
        await watcher.FailAsync("NotAPlayer", "Pass", gameId, Guid.NewGuid(), 0L);
        await watcher.FailAsync("NotAPlayer", "Resign", gameId, Guid.NewGuid());

        Assert.Empty((await black.JoinAsync(gameId)).Moves);
    }

    [Fact]
    public async Task 不合法的落子會說明原因()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        await black.PlayAsync(gameId, 40);
        await white.SyncWithAsync(black);

        var result = await white.SendAsync("Play", gameId, Guid.NewGuid(), white.State.TurnId, 40);

        Assert.Equal(new CommandResult(false, "Occupied", "此處已有棋子"), result);
    }

    [Fact]
    public async Task 沒有任何操作時時間到自動判負且雙方都收到()
    {
        await using var server = GoServer.Start();
        var (black, white, _) = await server.StartGameAsync(options: GoServer.Options(mainSeconds: 60));

        server.Time.Advance(TimeSpan.FromSeconds(149.9));
        Assert.Null(white.State.Result);
        server.Time.Advance(TimeSpan.FromSeconds(0.1));

        var expected = new ResultDto(Stone.White, EndReason.Timeout, null, null, null);
        Assert.Equal(expected, await black.WaitForResultAsync());
        Assert.Equal(expected, await white.WaitForResultAsync());
    }

    [Fact]
    public async Task 更動死子標記會即時顯示給對方並取消確認()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        await black.PlayAsync(gameId, 0);
        await white.SyncWithAsync(black);
        await white.PlayAsync(gameId, 40);
        await black.SyncWithAsync(white);
        await black.PassAsync(gameId);
        await white.SyncWithAsync(black);
        await white.PassAsync(gameId);
        await black.SyncWithAsync(white);
        var seen = black.State.MarksVersion;
        await black.OkAsync("ConfirmScore", gameId, Guid.NewGuid(), seen);
        await white.WaitForStateAsync(state => state.Black.Confirmed);

        await white.OkAsync("MarkDead", gameId, Guid.NewGuid(), 0, true);

        var state = await black.WaitForStateAsync(s => s.DeadStones.Count == 1);
        Assert.False(state.Black.Confirmed || state.White.Confirmed);
        Assert.Equal(81, state.Score!.White);
        await black.FailAsync("StaleMarks", "ConfirmScore", gameId, Guid.NewGuid(), seen);

        await black.OkAsync("ResumePlay", gameId, Guid.NewGuid());
        await white.WaitForStateAsync(s => s.Phase == MatchPhase.Playing && s.ToPlay == Stone.Black);
    }

    [Fact]
    public async Task 雙方同時標記同一塊死子不會互相抵銷()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        await black.PlayAsync(gameId, 40);
        await white.SyncWithAsync(black);
        await white.PassAsync(gameId);
        await black.SyncWithAsync(white);
        await black.PassAsync(gameId);

        await Task.WhenAll(
            black.OkAsync("MarkDead", gameId, Guid.NewGuid(), 40, true),
            white.OkAsync("MarkDead", gameId, Guid.NewGuid(), 40, true));

        Assert.Equal([40], (await black.JoinAsync(gameId)).State.DeadStones);
    }

    [Fact]
    public async Task 觀戰者看得到落子但看不到悔棋申請()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        var watcher = await server.ConnectAsync("wang");
        await watcher.JoinAsync(gameId);
        await black.PlayAsync(gameId, 40);
        await watcher.SyncWithAsync(black);

        await black.OkAsync("RequestUndo", gameId, Guid.NewGuid());
        await white.WaitForAsync<UndoNotice>(notice => notice.PendingUndoBy == Stone.Black);

        // 中途加入的觀戰者也不能從快照得知。
        var late = await server.ConnectAsync("wu");
        Assert.Equal(Stone.Empty, (await late.JoinAsync(gameId)).PendingUndoBy);
        Assert.Equal(Stone.Black, (await white.JoinAsync(gameId)).PendingUndoBy);

        await white.OkAsync("RespondUndo", gameId, Guid.NewGuid(), false);
        Assert.True((await black.WaitForAsync<UndoNotice>(n => n.PendingUndoBy == Stone.Empty)).Declined);
        await white.PlayAsync(gameId, 41);
        await watcher.SyncWithAsync(white);

        Assert.Empty(watcher.Received<UndoNotice>());
        Assert.False(watcher.SawGap);
        Assert.Equal(2, watcher.Moves.Count);
    }

    [Fact]
    public async Task 同意悔棋後所有人的手順都縮短()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        var watcher = await server.ConnectAsync("wang");
        await watcher.JoinAsync(gameId);
        await black.PlayAsync(gameId, 40);
        await white.SyncWithAsync(black);
        await white.PlayAsync(gameId, 41);
        await black.OkAsync("RequestUndo", gameId, Guid.NewGuid());
        await white.OkAsync("RespondUndo", gameId, Guid.NewGuid(), true);

        foreach (var client in new[] { black, white, watcher })
        {
            await client.WaitUntilAsync(() => client.State.TurnId == 3);
            Assert.Empty(client.Moves);
            Assert.Equal(Stone.Black, client.State.ToPlay);
        }
    }

    [Fact]
    public async Task 落子進行中加入的觀戰者不會漏掉或重複()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        var watchers = new List<GoClient>();
        foreach (var name in new[] { "wang", "wu", "hsu", "cheng" })
        {
            watchers.Add(await server.ConnectAsync(name));
        }

        var playing = Task.Run(async () =>
        {
            for (var point = 0; point < 40; point += 2)
            {
                await black.PlayAsync(gameId, point);
                await white.SyncWithAsync(black);
                await white.PlayAsync(gameId, point + 41);
                await black.SyncWithAsync(white);
            }
        });
        foreach (var watcher in watchers)
        {
            await watcher.JoinAsync(gameId);
        }

        await playing;

        foreach (var watcher in watchers)
        {
            await watcher.SyncWithAsync(black);
            Assert.False(watcher.SawGap);
            Assert.Equal(black.Moves.Select(move => (move.Number, move.Point)), watcher.Moves.Select(move => (move.Number, move.Point)));
        }
    }

    [Fact]
    public async Task 認輸後雙方可以立刻再約一局()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        var request = Guid.NewGuid();
        await black.OkAsync("Resign", gameId, request);
        await white.WaitForResultAsync();

        // 對局已移出記憶體，最後一個操作的重送仍回報成功，新的操作則被拒絕。
        await black.OkAsync("Resign", gameId, request);
        await black.FailAsync("GameOver", "Resign", gameId, Guid.NewGuid());

        Assert.NotEqual(gameId, await GoServer.StartGameAsync(white, black));
    }

    [Fact]
    public async Task 保存失敗時該手視為未發生且之後可以繼續()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        var request = Guid.NewGuid();

        server.StorageBroken = true;
        await black.FailAsync("StorageFailed", "Play", gameId, request, 0L, 40);
        Assert.Empty((await white.JoinAsync(gameId)).Moves);

        server.StorageBroken = false;
        await black.OkAsync("Play", gameId, request, 0L, 40);
        Assert.Single((await white.JoinAsync(gameId)).Moves);
    }
}
