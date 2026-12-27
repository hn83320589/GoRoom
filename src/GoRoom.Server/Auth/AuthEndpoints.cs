using System.Globalization;
using System.Security.Claims;
using GoRoom.Contracts;
using GoRoom.Server.Data;
using GoRoom.Server.Play;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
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
        IPasswordHasher<User> hasher)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.UserName == request.UserName);
        if (user is null
            || request.Password is null
            || hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
        {
            return Results.Json(
                new CommandResult(false, "InvalidLogin", "帳號或密碼不正確"),
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
                new Claim(ClaimTypes.Name, user.DisplayName),
            ],
            CookieAuthenticationDefaults.AuthenticationScheme);
        await http.SignInAsync(new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
        return Results.Ok(user.ToDto());
    }
}
