using System.Text.Json;
using GoRoom.Contracts;
using GoRoom.Engine;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GoRoom.Server.Data;

/// <summary>建立範例社員、範例棋譜，以及壓力測試用的機器人帳號。已有資料時不重複建立。</summary>
public sealed class DatabaseSeeder(
    IDbContextFactory<GoRoomDbContext> contexts,
    IPasswordHasher<User> hasher,
    IConfiguration configuration,
    TimeProvider time)
{
    public const string MemberPassword = "goroom123";
    public const string BotPassword = "bot-password";

    private static readonly (string UserName, string DisplayName)[] Members =
    [
        ("lin", "林文雄"), ("chen", "陳美惠"), ("wang", "王志明"), ("huang", "黃淑芬"), ("chang", "張建國"),
        ("liu", "劉怡君"), ("tsai", "蔡正豪"), ("wu", "吳秀琴"), ("hsu", "許家豪"), ("cheng", "鄭雅文"),
    ];

    public static string BotName(int number) => $"bot{number:000}";

    public async Task SeedAsync()
    {
        await using var db = await contexts.CreateDbContextAsync();
        if (configuration.GetValue("Seed:Samples", true) && !await db.Users.AnyAsync(u => u.UserName == Members[0].UserName))
        {
            db.Users.AddRange(Members.Select(member => CreateUser(member.UserName, member.DisplayName, MemberPassword)));
            await db.SaveChangesAsync();
            await AddSampleGamesAsync(db);
        }

        await AddBotsAsync(db, configuration.GetValue("Seed:Bots", 0));
        await db.SaveChangesAsync();
    }

    private async Task AddBotsAsync(GoRoomDbContext db, int count)
    {
        var existing = await db.Users.Select(u => u.UserName).ToHashSetAsync();
        foreach (var name in Enumerable.Range(1, count).Select(BotName).Where(name => !existing.Contains(name)))
        {
            db.Users.Add(CreateUser(name, $"機器人 {name[3..]}", BotPassword));
        }
    }

    private async Task AddSampleGamesAsync(GoRoomDbContext db)
    {
        var users = await db.Users.ToDictionaryAsync(u => u.UserName);
        await using var stream = typeof(DatabaseSeeder).Assembly
            .GetManifestResourceStream("GoRoom.Server.Data.Seed.games.json")
            ?? throw new InvalidOperationException("找不到範例棋譜資源。");
        var samples = await JsonSerializer.DeserializeAsync<List<SampleGame>>(stream, GoRoomJson.CreateOptions())
            ?? throw new InvalidOperationException("範例棋譜內容是空的。");

        foreach (var sample in samples)
        {
            var startedAt = time.GetUtcNow().UtcDateTime.AddDays(-sample.DaysAgo);
            var state = sample.ToState();
            var game = new Game
            {
                Id = Guid.NewGuid(),
                BlackUserId = users[sample.Black].Id,
                WhiteUserId = users[sample.White].Id,
                StartedAt = startedAt,
                EndedAt = startedAt.AddMinutes(sample.DurationMinutes),
            };
            game.Apply(state);
            game.Moves = [.. state.Moves.Select((move, index) => move.ToEntity(game.Id, index + 1))];
            db.Games.Add(game);
        }
    }

    private User CreateUser(string userName, string displayName, string password)
    {
        var user = new User { UserName = userName, DisplayName = displayName };
        user.PasswordHash = hasher.HashPassword(user, password);
        return user;
    }

    /// <summary>範例棋譜。手順以 SGF 座標表示，<c>--</c> 為虛手。</summary>
    private sealed record SampleGame(
        string Black,
        string White,
        int BoardSize,
        int Handicap,
        int MainMinutes,
        int Periods,
        int PeriodSeconds,
        int DaysAgo,
        int DurationMinutes,
        EndReason Result,
        string Moves,
        string Dead)
    {
        public MatchState ToState()
        {
            var settings = new MatchSettings(
                BoardSize,
                Handicap,
                new TimeSettings(TimeSpan.FromMinutes(MainMinutes), Periods, TimeSpan.FromSeconds(PeriodSeconds)));

            // 經過正式引擎，確保範例棋譜的每一手都合法。
            var game = new GoGame(BoardSize, Engine.Handicap.StonesFor(Handicap));
            foreach (var text in Moves.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (text == "--")
                {
                    game.Pass();
                }
                else if (game.TryPlay(ToPoint(text)) is { } error)
                {
                    throw new InvalidOperationException($"範例棋譜 {Black} 對 {White} 的 {text} 不合法：{error}。");
                }
            }

            var dead = Dead.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ToPoint).ToHashSet();
            var loser = game.ToPlay;
            var full = PlayerClock.Full(settings.Time);
            return new MatchState
            {
                Settings = settings,
                Moves = [.. game.Moves],
                Phase = MatchPhase.Finished,
                BlackClock = Result == EndReason.Timeout && loser == Stone.Black ? default : full,
                WhiteClock = Result == EndReason.Timeout && loser == Stone.White ? default : full,
                DeadStones = [.. dead.Order()],
                Result = Result == EndReason.Score
                    ? ToResult(AreaScorer.Score(game.Board, dead, settings.Komi))
                    : new MatchResult(loser.Opponent(), Result),
            };
        }

        private static MatchResult ToResult(AreaScore score) =>
            new(score.Winner, EndReason.Score, score.Margin, score.Black, score.White);

        private int ToPoint(string text) => (text[1] - 'a') * BoardSize + (text[0] - 'a');
    }
}
