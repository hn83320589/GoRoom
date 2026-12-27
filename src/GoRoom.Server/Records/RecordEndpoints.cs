using System.Text;
using GoRoom.Contracts;
using GoRoom.Engine;
using GoRoom.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace GoRoom.Server.Records;

/// <summary>已結束對局的列表、逐手重播資料與 SGF。</summary>
public static class RecordEndpoints
{
    private const int MaxPageSize = 100;

    public static void MapRecords(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/games").RequireAuthorization();
        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapGet("/{id:guid}/sgf", DownloadSgfAsync);
    }

    private static async Task<GameSummaryPage> ListAsync(GoRoomDbContext db, int skip = 0, int take = 20)
    {
        var finished = db.Games.AsNoTracking().Where(g => g.Phase == MatchPhase.Finished);
        var page = await finished
            .OrderByDescending(g => g.EndedAt)
            .Skip(Math.Max(0, skip))
            .Take(Math.Clamp(take, 1, MaxPageSize))
            .Include(g => g.Black)
            .Include(g => g.White)
            .Select(g => new { Game = g, MoveCount = g.Moves.Count })
            .ToListAsync();
        return new GameSummaryPage(
            await finished.CountAsync(),
            [.. page.Select(row => ToSummary(row.Game, row.MoveCount))]);
    }

    private static async Task<IResult> GetAsync(Guid id, GoRoomDbContext db)
    {
        if (await FindAsync(id, db) is not { } game)
        {
            return Results.NotFound();
        }

        var state = game.ToState();
        var score = state.Result!.Reason == EndReason.Score
            ? AreaScorer.Score(FinalBoard(state), state.DeadStones.ToHashSet(), state.Settings.Komi).ToDto()
            : null;
        return Results.Ok(new GameRecord(
            ToSummary(game, state.Moves.Count),
            [.. state.Moves.Select((move, index) => move.ToDto(index + 1))],
            score,
            state.DeadStones));
    }

    private static async Task<IResult> DownloadSgfAsync(Guid id, GoRoomDbContext db, TimeProvider time)
    {
        if (await FindAsync(id, db) is not { } game)
        {
            return Results.NotFound();
        }

        var localStart = TimeZoneInfo.ConvertTimeFromUtc(game.StartedAt, time.LocalTimeZone);
        var state = game.ToState();
        var sgf = SgfWriter.Write(new SgfRecord(
            game.Black!.DisplayName,
            game.White!.DisplayName,
            DateOnly.FromDateTime(localStart),
            state.Settings,
            state.Moves,
            state.Result));
        return Results.File(
            Encoding.UTF8.GetBytes(sgf),
            "application/x-go-sgf",
            $"goroom-{localStart:yyyyMMdd}-{game.Id.ToString("N")[..8]}.sgf");
    }

    private static Task<Game?> FindAsync(Guid id, GoRoomDbContext db) =>
        db.Games
            .AsNoTracking()
            .Include(g => g.Black)
            .Include(g => g.White)
            .Include(g => g.Moves)
            .SingleOrDefaultAsync(g => g.Id == id && g.Phase == MatchPhase.Finished);

    private static GameSummary ToSummary(Game game, int moveCount) => new(
        GameMapping.ToInfo(game.Id, game.Black!.ToDto(), game.White!.ToDto(), game.ToSettings()),
        game.ToResult()!.ToDto(),
        moveCount,
        game.StartedAt,
        game.EndedAt!.Value);

    private static Board FinalBoard(MatchState state)
    {
        var board = new Board(state.Settings.BoardSize);
        foreach (var stone in Handicap.StonesFor(state.Settings.Handicap))
        {
            board[stone] = Stone.Black;
        }

        foreach (var move in state.Moves)
        {
            if (move.Point is { } point)
            {
                board[point] = move.Color;
            }

            foreach (var captured in move.Captured)
            {
                board[captured] = Stone.Empty;
            }
        }

        return board;
    }
}
