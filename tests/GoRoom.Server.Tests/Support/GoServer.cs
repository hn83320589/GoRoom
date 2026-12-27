using System.Net.Http.Json;
using GoRoom.Contracts;
using GoRoom.Server.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace GoRoom.Server.Tests.Support;

/// <summary>
/// 以假時鐘執行的完整伺服器。資料保存在暫存目錄，可在同一份資料上重新啟動。
/// </summary>
public sealed class GoServer : IAsyncDisposable
{
    private readonly string _directory;
    private readonly List<GoClient> _clients = [];
    private WebApplicationFactory<Program> _factory;

    private GoServer(string directory, FakeTimeProvider time)
    {
        _directory = directory;
        Time = time;
        _factory = CreateFactory();
    }

    public FakeTimeProvider Time { get; }

    /// <summary>為 true 時，保存對局會失敗。</summary>
    public bool StorageBroken { get; set; }

    /// <summary>因 <see cref="StorageBroken"/> 而失敗的保存次數。</summary>
    public int FailedSaves { get; private set; }

    public IServiceProvider Services => _factory.Services;

    internal IOException FailSave()
    {
        FailedSaves++;
        return new IOException("模擬磁碟寫入失敗");
    }

    public static GoServer Start() => new(
        Directory.CreateTempSubdirectory("goroom-test-").FullName,
        new FakeTimeProvider(DateTimeOffset.UtcNow));

    /// <summary>正常關閉後，以同一份資料重新啟動；<paramref name="downtime"/> 為停機時間。</summary>
    public async Task RestartAsync(TimeSpan downtime)
    {
        await _factory.DisposeAsync();
        await ForgetClientsAsync();
        Time.Advance(downtime);
        _factory = CreateFactory();
        _ = _factory.Services;
    }

    /// <summary>
    /// 模擬程序被強制終止：直接複製執行中的資料庫檔案，由另一個伺服器接手，
    /// 原伺服器沒有機會執行任何關閉程序。
    /// </summary>
    public GoServer CloneAsIfCrashed(TimeSpan downtime)
    {
        var copy = Directory.CreateTempSubdirectory("goroom-test-").FullName;
        Directory.CreateDirectory(Path.Combine(copy, "keys"));
        foreach (var key in Directory.GetFiles(Path.Combine(_directory, "keys")))
        {
            File.Copy(key, Path.Combine(copy, "keys", Path.GetFileName(key)));
        }

        using (var source = new SqliteConnection($"Data Source={Path.Combine(_directory, "goroom.db")}"))
        using (var target = new SqliteConnection($"Data Source={Path.Combine(copy, "goroom.db")};Pooling=False"))
        {
            source.Open();
            target.Open();
            source.BackupDatabase(target);
        }

        var time = new FakeTimeProvider(Time.GetUtcNow() + downtime);
        var server = new GoServer(copy, time);
        _ = server.Services;
        return server;
    }

    public HttpClient CreateHttpClient() => _factory.CreateClient();

    public async Task<GoClient> ConnectAsync(string userName)
    {
        var client = await GoClient.ConnectAsync(_factory, userName);
        _clients.Add(client);
        return client;
    }

    /// <summary>建立一盤由第一位執黑的對局，雙方都已加入。</summary>
    public async Task<(GoClient Black, GoClient White, Guid GameId)> StartGameAsync(
        string black = "lin",
        string white = "chen",
        InviteOptions? options = null)
    {
        var first = await ConnectAsync(black);
        var second = await ConnectAsync(white);
        var gameId = await StartGameAsync(first, second, options);
        return (first, second, gameId);
    }

    public static async Task<Guid> StartGameAsync(GoClient black, GoClient white, InviteOptions? options = null)
    {
        await black.OkAsync("SendInvite", white.UserId, options ?? Options());
        var invite = await white.WaitForInviteAsync(black.UserId);
        await white.OkAsync("RespondInvite", invite.Id, true);
        var gameId = await black.WaitForGameStartedAsync();
        await white.WaitForGameStartedAsync();
        await black.JoinAsync(gameId);
        await white.JoinAsync(gameId);
        return gameId;
    }

    public static InviteOptions Options(
        int boardSize = 9,
        int handicap = 0,
        int mainSeconds = 3600,
        int periods = 3,
        int periodSeconds = 30,
        ColorChoice color = ColorChoice.Black) =>
        new(boardSize, handicap, new TimeSettingsDto(mainSeconds, periods, periodSeconds), color);

    public async ValueTask DisposeAsync()
    {
        await ForgetClientsAsync();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }

    private async Task ForgetClientsAsync()
    {
        foreach (var client in _clients)
        {
            await client.DisposeAsync();
        }

        _clients.Clear();
    }

    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Storage:Directory", _directory);
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(Time);

                // 測試不需要高強度雜湊，降低次數以縮短啟動時間。
                services.Configure<PasswordHasherOptions>(options => options.IterationCount = 1_000);
                services.AddSingleton<GameStore>(provider =>
                    ActivatorUtilities.CreateInstance<BreakableGameStore>(provider, this));
            });
        });
}

/// <summary>可以模擬寫入失敗的 GameStore。</summary>
public sealed class BreakableGameStore(
    Microsoft.EntityFrameworkCore.IDbContextFactory<GoRoomDbContext> contexts,
    TimeProvider time,
    GoServer server) : GameStore(contexts, time)
{
    public override Task SaveAsync(
        Guid id,
        int previousMoveCount,
        GoRoom.Engine.MatchState state,
        RequestKey? request) =>
        server.StorageBroken
            ? throw server.FailSave()
            : base.SaveAsync(id, previousMoveCount, state, request);
}

public static class LoginExtensions
{
    public static Task<HttpResponseMessage> LoginAsync(
        this HttpClient http,
        string userName,
        string password = DatabaseSeeder.MemberPassword) =>
        http.PostAsJsonAsync("/api/auth/login", new LoginRequest(userName, password));
}
