using GoRoom.Server.Data;
using Microsoft.AspNetCore.Identity;

namespace GoRoom.Server.Auth;

/// <summary>
/// 驗證密碼。帳號不存在時也以相同強度計算一次雜湊，不讓回應時間透露帳號是否存在。
/// </summary>
public sealed class PasswordVerifier
{
    private readonly IPasswordHasher<User> _hasher;
    private readonly User _nobody = new() { UserName = "", DisplayName = "" };

    public PasswordVerifier(IPasswordHasher<User> hasher)
    {
        _hasher = hasher;
        _nobody.PasswordHash = hasher.HashPassword(_nobody, Guid.NewGuid().ToString());
    }

    public bool Verify(User? user, string password)
    {
        var account = user ?? _nobody;
        var result = _hasher.VerifyHashedPassword(account, account.PasswordHash, password);
        return user is not null && result != PasswordVerificationResult.Failed;
    }
}
