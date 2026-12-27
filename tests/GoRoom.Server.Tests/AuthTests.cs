using System.Net;
using System.Net.Http.Json;
using System.Text;
using GoRoom.Contracts;
using GoRoom.Server.Tests.Support;

namespace GoRoom.Server.Tests;

public class AuthTests
{
    [Fact]
    public async Task 正確帳密可以登入並取得自己的資料()
    {
        await using var server = GoServer.Start();
        var http = server.CreateHttpClient();

        Assert.Equal(HttpStatusCode.OK, (await http.LoginAsync("lin")).StatusCode);

        var me = await http.GetFromJsonAsync<PlayerDto>("/api/auth/me");
        Assert.Equal("林文雄", me!.Name);
    }

    [Theory]
    [InlineData("lin", "wrong")]
    [InlineData("nobody", "goroom123")]
    [InlineData("a-name-that-is-longer-than-32-chars", "goroom123")]
    public async Task 錯誤帳密會被拒絕(string userName, string password)
    {
        await using var server = GoServer.Start();

        var response = await server.CreateHttpClient().LoginAsync(userName, password);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("""{"userName":"lin"}""")]
    [InlineData("""{"userName":"nobody"}""")]
    [InlineData("""{"password":"goroom123"}""")]
    public async Task 缺少欄位時不論帳號是否存在都回應401(string body)
    {
        await using var server = GoServer.Start();

        var response = await server.CreateHttpClient().PostAsync(
            "/api/auth/login",
            new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("lin")]
    [InlineData("nobody")]
    public async Task 連續失敗5次後暫停登入且不透露帳號是否存在(string userName)
    {
        await using var server = GoServer.Start();
        var http = server.CreateHttpClient();
        await FailAsync(http, userName, times: 5);
        server.Time.Advance(TimeSpan.FromSeconds(60));

        // 暫停期間密碼正確也不受理，否則仍可繼續猜。
        var response = await http.LoginAsync(userName);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(240), response.Headers.RetryAfter!.Delta);
        Assert.Equal(
            new CommandResult(false, "TooManyAttempts", "登入失敗次數過多，請在 4 分鐘後再試"),
            await response.Content.ReadFromJsonAsync<CommandResult>());
    }

    [Fact]
    public async Task 暫停登入滿5分鐘後恢復()
    {
        await using var server = GoServer.Start();
        var http = server.CreateHttpClient();
        await FailAsync(http, "lin", times: 5);

        server.Time.Advance(TimeSpan.FromSeconds(299.9));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await http.LoginAsync("lin")).StatusCode);
        server.Time.Advance(TimeSpan.FromSeconds(0.1));

        Assert.Equal(HttpStatusCode.OK, (await http.LoginAsync("lin")).StatusCode);
    }

    [Fact]
    public async Task 登入成功後失敗次數重新計算()
    {
        await using var server = GoServer.Start();
        var http = server.CreateHttpClient();

        await FailAsync(http, "lin", times: 4);
        Assert.Equal(HttpStatusCode.OK, (await http.LoginAsync("lin")).StatusCode);
        await FailAsync(http, "lin", times: 4);

        Assert.Equal(HttpStatusCode.OK, (await http.LoginAsync("lin")).StatusCode);
    }

    [Fact]
    public async Task 暫停登入不影響其他帳號與已登入的裝置()
    {
        await using var server = GoServer.Start();
        var phone = server.CreateHttpClient();
        await phone.LoginAsync("lin");
        var stranger = server.CreateHttpClient();
        await FailAsync(stranger, "lin", times: 5);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await stranger.LoginAsync("lin")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await stranger.LoginAsync("chen")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await phone.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task 同時送出大量嘗試也只受理5次()
    {
        await using var server = GoServer.Start();
        var http = server.CreateHttpClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => http.LoginAsync("lin", "wrong")));

        Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.Unauthorized));
        Assert.Equal(15, responses.Count(response => response.StatusCode == HttpStatusCode.TooManyRequests));
    }

    [Theory]
    [InlineData("/api/auth/me")]
    [InlineData("/api/games")]
    [InlineData("/hubs/go")]
    public async Task 未登入時一律回應401(string path)
    {
        await using var server = GoServer.Start();

        var response = await server.CreateHttpClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task 登出後不能再存取()
    {
        await using var server = GoServer.Start();
        var http = server.CreateHttpClient();
        await http.LoginAsync("lin");

        await http.PostAsync("/api/auth/logout", null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/auth/me")).StatusCode);
    }

    private static async Task FailAsync(HttpClient http, string userName, int times)
    {
        for (var i = 0; i < times; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.LoginAsync(userName, "wrong")).StatusCode);
        }
    }
}
