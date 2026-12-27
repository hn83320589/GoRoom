using GoRoom.Contracts;
using GoRoom.Server.Auth;
using GoRoom.Server.Data;
using GoRoom.Server.Play;
using GoRoom.Server.Records;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

var storage = Directory.CreateDirectory(Path.Combine(
    builder.Environment.ContentRootPath,
    builder.Configuration["Storage:Directory"] ?? ".data")).FullName;

services.AddSingleton(TimeProvider.System);

// 登入 Cookie 的加密金鑰必須保存，否則伺服器重新啟動後所有人都會被登出。
services.AddDataProtection()
    .SetApplicationName("GoRoom")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(storage, "keys")));
services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "goroom";
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromDays(30);
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
});
services.AddAuthorization();

services.ConfigureHttpJsonOptions(options => GoRoomJson.Configure(options.SerializerOptions));
services
    .AddSignalR(options =>
    {
        // 較預設值更快察覺訊號消失；逾時維持在心跳間隔的兩倍以上。
        options.KeepAliveInterval = TimeSpan.FromSeconds(5);
        options.ClientTimeoutInterval = TimeSpan.FromSeconds(15);
    })
    .AddJsonProtocol(options => GoRoomJson.Configure(options.PayloadSerializerOptions));

services.AddDbContextFactory<GoRoomDbContext>(options =>
    options.UseSqlite($"Data Source={Path.Combine(storage, "goroom.db")}"));
services.AddSingleton<GameStore>();
services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
services.AddSingleton<LoginThrottle>();
services.AddSingleton<PasswordVerifier>();
services.AddTransient<DatabaseSeeder>();

services.AddSingleton<MemberDirectory>();
services.AddSingleton<PresenceTracker>();
services.AddSingleton<LobbyNotifier>();
services.AddSingleton<GameRegistry>();
services.AddSingleton<LobbyService>();
services.AddHostedService<GameLifecycleService>();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();
app.MapAuth();
app.MapRecords();
app.MapHub<GoHub>(HubRoutes.Go);

// 開始接受連線之前完成：更新資料庫結構、建立範例資料、恢復進行中的對局。
await using (var db = await app.Services.GetRequiredService<IDbContextFactory<GoRoomDbContext>>().CreateDbContextAsync())
{
    await db.Database.MigrateAsync();
}

await app.Services.GetRequiredService<DatabaseSeeder>().SeedAsync();
await app.Services.GetRequiredService<MemberDirectory>().LoadAsync();
await app.Services.GetRequiredService<GameRegistry>().RestoreAsync();

app.Run();

/// <summary>供整合測試的 WebApplicationFactory 使用。</summary>
public partial class Program;
