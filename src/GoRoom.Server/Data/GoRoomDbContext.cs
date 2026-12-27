using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace GoRoom.Server.Data;

public sealed class GoRoomDbContext(DbContextOptions<GoRoomDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Game> Games => Set<Game>();
    public DbSet<GameMove> Moves => Set<GameMove>();
    public DbSet<ProcessedRequest> ProcessedRequests => Set<ProcessedRequest>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configuration) =>
        configuration.Properties<DateTime>().HaveConversion<UtcConverter>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<User>(user =>
        {
            user.Property(u => u.UserName).HasMaxLength(User.MaxUserNameLength);
            user.Property(u => u.DisplayName).HasMaxLength(32);
            user.HasIndex(u => u.UserName).IsUnique();
        });

        model.Entity<Game>(game =>
        {
            game.HasOne(g => g.Black).WithMany().HasForeignKey(g => g.BlackUserId).OnDelete(DeleteBehavior.Restrict);
            game.HasOne(g => g.White).WithMany().HasForeignKey(g => g.WhiteUserId).OnDelete(DeleteBehavior.Restrict);
            game.HasMany(g => g.Moves).WithOne().HasForeignKey(m => m.GameId);
            game.Property(g => g.Phase).HasConversion<string>().HasMaxLength(16);
            game.Property(g => g.PendingUndoBy).HasConversion<string>().HasMaxLength(8);
            game.Property(g => g.Winner).HasConversion<string>().HasMaxLength(8);
            game.Property(g => g.EndReason).HasConversion<string>().HasMaxLength(16);
            game.HasIndex(g => g.Phase);
            game.HasIndex(g => g.EndedAt);
        });

        model.Entity<GameMove>(move =>
        {
            move.HasKey(m => new { m.GameId, m.Number });
            move.Property(m => m.Color).HasConversion<string>().HasMaxLength(8);
        });

        model.Entity<ProcessedRequest>(request =>
        {
            request.HasKey(r => new { r.GameId, r.UserId, r.RequestId });
            request.HasOne<Game>().WithMany().HasForeignKey(r => r.GameId);
        });
    }

    /// <summary>SQLite 不保存時區，讀回時補上 UTC。</summary>
    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        value => value.ToUniversalTime(),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
