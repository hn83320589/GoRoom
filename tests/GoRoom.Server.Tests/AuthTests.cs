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
}
