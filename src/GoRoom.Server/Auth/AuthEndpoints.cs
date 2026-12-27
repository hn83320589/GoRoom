using System.Globalization;
using System.Security.Claims;
using GoRoom.Contracts;
using GoRoom.Server.Data;
using GoRoom.Server.Play;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace GoRoom.Server.Auth;

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");
        group.MapPost("/login", LoginAsync);
        group.MapPost("/logout", (HttpContext http) => http.SignOutAsync()).RequireAuthorization();
        group.MapGet("/me", (ClaimsPrincipal user, MemberDirectory members) =>
            members.Find(user.UserId()) is { } me ? Results.Ok(me) : Results.Unauthorized()).RequireAuthorization();
    }

    public static int UserId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!, CultureInfo.InvariantCulture);

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        HttpContext http,
        GoRoomDbContext db,
        LoginThrottle throttle,
        PasswordVerifier passwords)
    {
        // 查詢帳號之前就能判定的錯誤，結果與帳號是否存在無關。
        if (request.UserName is null or { Length: > User.MaxUserNameLength } || request.Password is null)
        {
            return InvalidLogin();
        }

        if (!throttle.TryBegin(request.UserName, out var retryAfter))
        {
            http.Response.Headers.RetryAfter =
                Math.Ceiling(retryAfter.Value.TotalSeconds).ToString(CultureInfo.InvariantCulture);
            return Results.Json(
                new CommandResult(
                    false,
                    "TooManyAttempts",
                    $"登入失敗次數過多，請在 {Math.Ceiling(retryAfter.Value.TotalMinutes)} 分鐘後再試"),
                statusCode: StatusCodes.Status429TooManyRequests);
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.UserName == request.UserName);
        if (!passwords.Verify(user, request.Password) || user is null)
        {
            return InvalidLogin();
        }

        throttle.Reset(request.UserName);

        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
                new Claim(ClaimTypes.Name, user.DisplayName),
            ],
            CookieAuthenticationDefaults.AuthenticationScheme);
        await http.SignInAsync(new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
        return Results.Ok(user.ToDto());
    }

    private static IResult InvalidLogin() => Results.Json(
        new CommandResult(false, "InvalidLogin", "帳號或密碼不正確"),
        statusCode: StatusCodes.Status401Unauthorized);
}
