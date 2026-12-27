using GoRoom.Contracts;
using GoRoom.Engine;
using GoRoom.Server.Tests.Support;

namespace GoRoom.Server.Tests;

public class LobbyTests
{
    [Fact]
    public async Task 大廳顯示在線與對局中()
    {
        await using var server = GoServer.Start();
        var (black, white, gameId) = await server.StartGameAsync();
        var viewer = await server.ConnectAsync("wang");

        var lobby = await viewer.InvokeAsync<LobbySnapshot>("JoinLobby");

        Assert.Equal(gameId, lobby.Members.Single(m => m.Id == black.UserId).GameId);
        Assert.Equal(gameId, lobby.Members.Single(m => m.Id == white.UserId).GameId);
        Assert.True(lobby.Members.Single(m => m.Id == viewer.UserId) is { Online: true, GameId: null });
        Assert.Equal(3, lobby.Members.Count(m => m.Online));
        Assert.Equal(gameId, Assert.Single(lobby.Games).Id);
    }

    [Fact]
    public async Task 有人上線時推送給大廳()
    {
        await using var server = GoServer.Start();
        var viewer = await server.ConnectAsync("wang");
        await viewer.InvokeAsync<LobbySnapshot>("JoinLobby");
        server.Time.Advance(TimeSpan.FromSeconds(1));

        var newcomer = await server.ConnectAsync("lin");
        server.Time.Advance(TimeSpan.FromSeconds(1));

        await viewer.WaitForAsync<LobbySnapshot>(l => l.Members.Single(m => m.Id == newcomer.UserId).Online);
    }

    [Fact]
    public async Task 指定執白時對方執黑()
    {
        await using var server = GoServer.Start();
        var inviter = await server.ConnectAsync("lin");
        var other = await server.ConnectAsync("chen");

        var gameId = await GoServer.StartGameAsync(inviter, other, GoServer.Options(color: ColorChoice.White));

        Assert.Equal(Stone.White, (await inviter.JoinAsync(gameId)).You);
        Assert.Equal(Stone.Black, (await other.JoinAsync(gameId)).You);
    }

    [Fact]
    public async Task 讓子局擺好棋子且白先()
    {
        await using var server = GoServer.Start();
        var (black, _, gameId) = await server.StartGameAsync(options: GoServer.Options(boardSize: 19, handicap: 5));

        var snapshot = await black.JoinAsync(gameId);

        Assert.Equal(5, snapshot.Info.HandicapStones.Count);
        Assert.Equal(0.5m, snapshot.Info.Komi);
        Assert.Equal(Stone.White, snapshot.State.ToPlay);
    }

    [Fact]
    public async Task 婉拒後雙方的約局都移除()
    {
        await using var server = GoServer.Start();
        var (inviter, other, invite) = await InviteAsync(server);

        await other.OkAsync("RespondInvite", invite.Id, false);

        Assert.Equal(InviteCloseReason.Declined, (await inviter.WaitForAsync<InviteClosed>()).Reason);
        await inviter.WaitForNoInvitesAsync();
        await other.WaitForNoInvitesAsync();
    }

    [Fact]
    public async Task 六十秒未回應自動失效()
    {
        await using var server = GoServer.Start();
        var (inviter, other, invite) = await InviteAsync(server);

        server.Time.Advance(TimeSpan.FromSeconds(59.9));
        Assert.Empty(inviter.Received<InviteClosed>());
        server.Time.Advance(TimeSpan.FromSeconds(0.1));

        Assert.Equal(InviteCloseReason.Expired, (await inviter.WaitForAsync<InviteClosed>()).Reason);
        await other.FailAsync("InviteNotFound", "RespondInvite", invite.Id, true);
    }

    [Fact]
    public async Task 發出者可以撤回而第三者不能回應()
    {
        await using var server = GoServer.Start();
        var (inviter, other, invite) = await InviteAsync(server);
        var stranger = await server.ConnectAsync("wang");

        await stranger.FailAsync("InviteNotFound", "RespondInvite", invite.Id, true);
        await inviter.OkAsync("CancelInvite", invite.Id);

        await other.FailAsync("InviteNotFound", "RespondInvite", invite.Id, true);
    }

    [Fact]
    public async Task 對局中不能再約局或被約()
    {
        await using var server = GoServer.Start();
        var (black, white, _) = await server.StartGameAsync();
        var third = await server.ConnectAsync("wang");

        await black.FailAsync("AlreadyPlaying", "SendInvite", third.UserId, GoServer.Options());
        await third.FailAsync("AlreadyPlaying", "SendInvite", white.UserId, GoServer.Options());
    }

    [Fact]
    public async Task 不能約離線的人自己或不存在的人()
    {
        await using var server = GoServer.Start();
        var client = await server.ConnectAsync("lin");

        await client.FailAsync("Offline", "SendInvite", client.UserId + 1, GoServer.Options());
        await client.FailAsync("InvalidOpponent", "SendInvite", client.UserId, GoServer.Options());
        await client.FailAsync("InvalidOpponent", "SendInvite", 9999, GoServer.Options());
    }

    public static TheoryData<InviteOptions> InvalidOptions => new()
    {
        GoServer.Options(boardSize: 11),
        GoServer.Options(boardSize: 13, handicap: 2),
        GoServer.Options(boardSize: 19, handicap: 1),
        GoServer.Options(boardSize: 19, handicap: 10),
        GoServer.Options(boardSize: 19, handicap: 3, color: ColorChoice.Random),
        GoServer.Options(mainSeconds: -1),
        GoServer.Options(periods: 0),
        GoServer.Options(periodSeconds: 5),
        GoServer.Options(color: (ColorChoice)99),
        GoServer.Options() with { Time = null! },
        null!,
    };

    [Theory]
    [MemberData(nameof(InvalidOptions))]
    public async Task 不合規定的約局條件會被拒絕(InviteOptions options)
    {
        await using var server = GoServer.Start();
        var client = await server.ConnectAsync("lin");
        var other = await server.ConnectAsync("chen");

        await client.FailAsync("InvalidInvite", "SendInvite", other.UserId, options);
    }

    [Fact]
    public async Task 同時接受兩張約局只會成立一盤()
    {
        await using var server = GoServer.Start();
        var target = await server.ConnectAsync("lin");
        var first = await server.ConnectAsync("chen");
        var second = await server.ConnectAsync("wang");
        await first.OkAsync("SendInvite", target.UserId, GoServer.Options());
        await second.OkAsync("SendInvite", target.UserId, GoServer.Options());
        var inviteA = await target.WaitForInviteAsync(first.UserId);
        var inviteB = await target.WaitForInviteAsync(second.UserId);

        // 同一人用另一個裝置同時按下接受，才會真正同時抵達。
        var tablet = await server.ConnectAsync("lin");
        var results = await Task.WhenAll(
            target.SendAsync("RespondInvite", inviteA.Id, true),
            tablet.SendAsync("RespondInvite", inviteB.Id, true));

        Assert.Single(results, result => result.Ok);
        var lobby = await target.InvokeAsync<LobbySnapshot>("JoinLobby");
        Assert.Single(lobby.Games);
        await target.WaitForNoInvitesAsync();
    }

    private static async Task<(GoClient Inviter, GoClient Other, InviteDto Invite)> InviteAsync(GoServer server)
    {
        var inviter = await server.ConnectAsync("lin");
        var other = await server.ConnectAsync("chen");
        await inviter.OkAsync("SendInvite", other.UserId, GoServer.Options());
        return (inviter, other, await other.WaitForInviteAsync(inviter.UserId));
    }
}
