using GoRoom.Engine;
using Microsoft.EntityFrameworkCore;

namespace GoRoom.Server.Data;

public sealed record StoredGame(Guid Id, User Black, User White, MatchState State, IReadOnlySet<RequestKey> Requests);

/// <summary>一次操作的識別。包含使用者，避免以他人的編號探測結果。</summary>
public readonly record struct RequestKey(int UserId, Guid RequestId);

/// <summary>執行中對局每秒記錄的時間量。</summary>
public sealed record TimeCheckpoint(
    Guid GameId,
    long Revision,
    TimeSpan TurnElapsed,
    TimeSpan? BlackDisconnected,
    TimeSpan? WhiteDisconnected);

/// <summary>
/// 對局的存取。SQLite 同時只允許一個寫入者，因此寫入在此排隊，避免 database is locked。
/// </summary>
public class GameStore(IDbContextFactory<GoRoomDbContext> contexts, TimeProvider time) : IDisposable
{
    private readonly SemaphoreSlim _writer = new(1, 1);

    public async Task CreateAsync(Guid id, int blackUserId, int whiteUserId, MatchState state)
    {
        var game = new Game
        {
            Id = id,
            BlackUserId = blackUserId,
            WhiteUserId = whiteUserId,
            StartedAt = time.GetUtcNow().UtcDateTime,
        };
        game.Apply(state);

        await WriteAsync(async db =>
        {
            db.Games.Add(game);
            await db.SaveChangesAsync();
        });
    }

    /// <summary>在同一個交易中保存狀態、手順差異與操作編號。</summary>
    public virtual Task SaveAsync(Guid id, int previousMoveCount, MatchState state, RequestKey? request) =>
        WriteAsync(async db =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();

            var game = await db.Games.SingleAsync(g => g.Id == id);
            game.Apply(state);
            if (state.Result is not null)
            {
                game.EndedAt = time.GetUtcNow().UtcDateTime;
            }

            if (state.Moves.Count < previousMoveCount)
            {
                await db.Moves.Where(m => m.GameId == id && m.Number > state.Moves.Count).ExecuteDeleteAsync();
            }

            for (var index = previousMoveCount; index < state.Moves.Count; index++)
            {
                db.Moves.Add(state.Moves[index].ToEntity(id, index + 1));
            }

            if (request is { } key)
            {
                db.ProcessedRequests.Add(new ProcessedRequest
                {
                    GameId = id,
                    UserId = key.UserId,
                    RequestId = key.RequestId,
                });
            }

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        });

    /// <summary>
    /// 記錄經過的時間。以 Revision 為條件：若狀態在擷取後又有變動，舊的時間量不可覆蓋新狀態。
    /// </summary>
    public Task CheckpointAsync(IReadOnlyCollection<TimeCheckpoint> checkpoints) =>
        WriteAsync(async db =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            foreach (var checkpoint in checkpoints)
            {
                await db.Games
                    .Where(g => g.Id == checkpoint.GameId && g.Revision == checkpoint.Revision)
                    .ExecuteUpdateAsync(update => update
                        .SetProperty(g => g.TurnElapsed, checkpoint.TurnElapsed)
                        .SetProperty(g => g.BlackDisconnected, checkpoint.BlackDisconnected)
                        .SetProperty(g => g.WhiteDisconnected, checkpoint.WhiteDisconnected));
            }

            await transaction.CommitAsync();
        });

    public async Task<IReadOnlyList<StoredGame>> LoadActiveAsync()
    {
        await using var db = await contexts.CreateDbContextAsync();
        var games = await WithDetails(db).Where(g => g.Phase != MatchPhase.Finished).ToListAsync();
        var stored = new List<StoredGame>();
        foreach (var game in games)
        {
            stored.Add(await ToStoredAsync(db, game));
        }

        return stored;
    }

    public async Task<StoredGame?> LoadAsync(Guid id)
    {
        await using var db = await contexts.CreateDbContextAsync();
        var game = await WithDetails(db).SingleOrDefaultAsync(g => g.Id == id);
        return game is null ? null : await ToStoredAsync(db, game);
    }

    public void Dispose()
    {
        _writer.Dispose();
        GC.SuppressFinalize(this);
    }

    private static IQueryable<Game> WithDetails(GoRoomDbContext db) =>
        db.Games.AsNoTracking().Include(g => g.Black).Include(g => g.White).Include(g => g.Moves);

    private static async Task<StoredGame> ToStoredAsync(GoRoomDbContext db, Game game)
    {
        var requests = await db.ProcessedRequests
            .Where(r => r.GameId == game.Id)
            .Select(r => new RequestKey(r.UserId, r.RequestId))
            .ToListAsync();
        return new StoredGame(game.Id, game.Black!, game.White!, game.ToState(), requests.ToHashSet());
    }

    private async Task WriteAsync(Func<GoRoomDbContext, Task> write)
    {
        await _writer.WaitAsync();
        try
        {
            await using var db = await contexts.CreateDbContextAsync();
            await write(db);
        }
        finally
        {
            _writer.Release();
        }
    }
}
