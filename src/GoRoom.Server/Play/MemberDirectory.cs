using GoRoom.Contracts;
using GoRoom.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace GoRoom.Server.Play;

/// <summary>社員名單。帳號只在啟動時由範例資料建立，因此啟動後載入一次即可。</summary>
public sealed class MemberDirectory(IDbContextFactory<GoRoomDbContext> contexts)
{
    private Dictionary<int, PlayerDto> _members = [];

    public IReadOnlyCollection<PlayerDto> All => _members.Values;

    public async Task LoadAsync()
    {
        await using var db = await contexts.CreateDbContextAsync();
        _members = await db.Users.OrderBy(u => u.Id).ToDictionaryAsync(u => u.Id, u => u.ToDto());
    }

    public PlayerDto? Find(int userId) => _members.GetValueOrDefault(userId);
}
