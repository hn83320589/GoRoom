using System.Net;
using System.Net.Http.Json;
using GoRoom.Contracts;
using GoRoom.Engine;
using GoRoom.Server.Tests.Support;

namespace GoRoom.Server.Tests;

public class RecordTests
{
    [Fact]
    public async Task 範例資料包含各種結束方式的棋譜()
    {
        await using var server = GoServer.Start();
        var page = await ListAsync(await LoginAsync(server));

        Assert.Equal(5, page.Total);
        Assert.Contains(page.Items, game => game.Info.Handicap > 0);
        Assert.Contains(page.Items, game => game.Result.Reason == EndReason.Timeout);
        Assert.Contains(page.Items, game => game.Result.Reason == EndReason.Resignation);
        Assert.Contains(page.Items, game => game.Result.Reason == EndReason.Score);
        Assert.Equal(page.Items.OrderByDescending(game => game.EndedAt), page.Items);
    }

    [Fact]
    public async Task 範例資料至少有八位社員()
    {
        await using var server = GoServer.Start();
        var client = await server.ConnectAsync("lin");

        var lobby = await client.InvokeAsync<LobbySnapshot>("JoinLobby");

        Assert.True(lobby.Members.Count >= 8);
    }

    /// <summary>範例棋譜由 GNU Go 自我對弈產生，勝負應與它以中國規則計算的結果相同。</summary>
    [Theory]
    [InlineData(9, "W", 2.5)]
    [InlineData(13, "W", 14.5)]
    public async Task 計分與GNU_Go的結果相同(int boardSize, string winner, double margin)
    {
        await using var server = GoServer.Start();
        var page = await ListAsync(await LoginAsync(server));

        var game = page.Items.Single(g => g.Info.BoardSize == boardSize && g.Result.Reason == EndReason.Score);

        Assert.Equal(winner == "B" ? Stone.Black : Stone.White, game.Result.Winner);
        Assert.Equal((decimal)margin, game.Result.Margin);
    }

    [Fact]
    public async Task 可以取得逐手重播資料與SGF()
    {
        await using var server = GoServer.Start();
        var http = await LoginAsync(server);
        var game = (await ListAsync(http)).Items.Single(g => g.Info.Handicap == 4);

        var record = await http.GetFromJsonAsync<GameRecord>($"/api/games/{game.Info.Id}", GoRoomJson.CreateOptions());
        var sgf = await http.GetAsync($"/api/games/{game.Info.Id}/sgf");
        var text = await sgf.Content.ReadAsStringAsync();

        Assert.Equal(game.MoveCount, record!.Moves.Count);
        Assert.Equal(Stone.White, record.Moves[0].Color);
        Assert.Contains(record.Moves, move => move.Captured.Count > 0);
        Assert.Equal("application/x-go-sgf", sgf.Content.Headers.ContentType!.MediaType);
        Assert.Contains("HA[4]", text);
        Assert.Contains("KM[0.5]", text);
        Assert.Contains("PB[蔡正豪]", text);
    }

    [Fact]
    public async Task 進行中的對局不提供棋譜()
    {
        await using var server = GoServer.Start();
        var (_, _, gameId) = await server.StartGameAsync();

        var response = await (await LoginAsync(server)).GetAsync($"/api/games/{gameId}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<HttpClient> LoginAsync(GoServer server)
    {
        var http = server.CreateHttpClient();
        (await http.LoginAsync("lin")).EnsureSuccessStatusCode();
        return http;
    }

    private static async Task<GameSummaryPage> ListAsync(HttpClient http) =>
        (await http.GetFromJsonAsync<GameSummaryPage>("/api/games", GoRoomJson.CreateOptions()))!;
}
