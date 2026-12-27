using GoRoom.Server.Auth;
using GoRoom.Server.Data;
using Microsoft.AspNetCore.Identity;

namespace GoRoom.Server.Tests;

public class PasswordVerifierTests
{
    private readonly RecordingHasher _hasher = new();

    [Fact]
    public void 只有帳號存在且密碼正確才通過()
    {
        var user = NewUser("goroom123");
        var verifier = new PasswordVerifier(_hasher);

        Assert.True(verifier.Verify(user, "goroom123"));
        Assert.False(verifier.Verify(user, "wrong"));
        Assert.False(verifier.Verify(null, "goroom123"));
    }

    /// <summary>直接量測時間並不穩定，改為確認兩種情況都做了一次相同強度的雜湊計算。</summary>
    [Fact]
    public void 帳號不存在時仍計算一次相同強度的雜湊()
    {
        var user = NewUser("goroom123");
        var verifier = new PasswordVerifier(_hasher);

        verifier.Verify(user, "wrong");
        verifier.Verify(null, "wrong");

        Assert.Equal(2, _hasher.Verified.Count);
        Assert.Equal(Strength(_hasher.Verified[0]), Strength(_hasher.Verified[1]));
    }

    private User NewUser(string password)
    {
        var user = new User { UserName = "lin", DisplayName = "林文雄" };
        user.PasswordHash = _hasher.HashPassword(user, password);
        return user;
    }

    /// <summary>雜湊開頭的 13 個位元組是格式、演算法、計算次數與鹽的長度。</summary>
    private static string Strength(string hash) => Convert.ToHexString(Convert.FromBase64String(hash)[..13]);

    private sealed class RecordingHasher : IPasswordHasher<User>
    {
        private readonly PasswordHasher<User> _inner = new();

        public List<string> Verified { get; } = [];

        public string HashPassword(User user, string password) => _inner.HashPassword(user, password);

        public PasswordVerificationResult VerifyHashedPassword(User user, string hashedPassword, string providedPassword)
        {
            Verified.Add(hashedPassword);
            return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }
}
