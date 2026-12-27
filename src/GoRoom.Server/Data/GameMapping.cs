using GoRoom.Contracts;
using GoRoom.Engine;

namespace GoRoom.Server.Data;

/// <summary>資料表、引擎狀態與傳輸型別之間的轉換。</summary>
public static class GameMapping
{
    public static MatchState ToState(this Game game) => new()
    {
        Settings = game.ToSettings(),
        Moves = [.. game.Moves.OrderBy(move => move.Number).Select(move => new Move(move.Color, move.Point, move.Captured))],
        Phase = game.Phase,
        BlackClock = new PlayerClock(game.BlackMainLeft, game.BlackPeriodsLeft),
        WhiteClock = new PlayerClock(game.WhiteMainLeft, game.WhitePeriodsLeft),
        TurnElapsed = game.TurnElapsed,
        BlackDisconnected = game.BlackDisconnected,
        WhiteDisconnected = game.WhiteDisconnected,
        DeadStones = game.DeadStones,
        BlackConfirmed = game.BlackConfirmed,
        WhiteConfirmed = game.WhiteConfirmed,
        Revision = game.Revision,
        TurnId = game.TurnId,
        MarksVersion = game.MarksVersion,
        ResumedAtMove = game.ResumedAtMove,
        PendingUndoBy = game.PendingUndoBy,
        BlackUndoTurn = game.BlackUndoTurn,
        WhiteUndoTurn = game.WhiteUndoTurn,
        Result = game.ToResult(),
    };

    public static MatchSettings ToSettings(this Game game) =>
        new(game.BoardSize, game.Handicap, new TimeSettings(game.MainTime, game.Periods, game.PeriodTime));

    public static MatchResult? ToResult(this Game game) => game is { Winner: { } winner, EndReason: { } reason }
        ? new MatchResult(winner, reason, game.Margin, game.BlackArea, game.WhiteArea)
        : null;

    public static void Apply(this Game game, MatchState state)
    {
        game.BoardSize = state.Settings.BoardSize;
        game.Handicap = state.Settings.Handicap;
        game.MainTime = state.Settings.Time.Main;
        game.Periods = state.Settings.Time.Periods;
        game.PeriodTime = state.Settings.Time.Period;
        game.Phase = state.Phase;
        game.Revision = state.Revision;
        game.TurnId = state.TurnId;
        game.ResumedAtMove = state.ResumedAtMove;
        game.TurnElapsed = state.TurnElapsed;
        game.BlackMainLeft = state.BlackClock.Main;
        game.BlackPeriodsLeft = state.BlackClock.Periods;
        game.BlackDisconnected = state.BlackDisconnected;
        game.WhiteMainLeft = state.WhiteClock.Main;
        game.WhitePeriodsLeft = state.WhiteClock.Periods;
        game.WhiteDisconnected = state.WhiteDisconnected;
        game.MarksVersion = state.MarksVersion;
        game.DeadStones = [.. state.DeadStones];
        game.BlackConfirmed = state.BlackConfirmed;
        game.WhiteConfirmed = state.WhiteConfirmed;
        game.PendingUndoBy = state.PendingUndoBy;
        game.BlackUndoTurn = state.BlackUndoTurn;
        game.WhiteUndoTurn = state.WhiteUndoTurn;
        game.Winner = state.Result?.Winner;
        game.EndReason = state.Result?.Reason;
        game.Margin = state.Result?.Margin;
        game.BlackArea = state.Result?.BlackArea;
        game.WhiteArea = state.Result?.WhiteArea;
    }

    public static GameMove ToEntity(this Move move, Guid gameId, int number) => new()
    {
        GameId = gameId,
        Number = number,
        Color = move.Color,
        Point = move.Point,
        Captured = [.. move.Captured],
    };

    public static PlayerDto ToDto(this User user) => new(user.Id, user.DisplayName);

    public static GameInfo ToInfo(Guid id, PlayerDto black, PlayerDto white, MatchSettings settings) => new(
        id,
        black,
        white,
        settings.BoardSize,
        settings.Handicap,
        settings.Komi,
        new TimeSettingsDto(
            (int)settings.Time.Main.TotalSeconds,
            settings.Time.Periods,
            (int)settings.Time.Period.TotalSeconds),
        Handicap.StonesFor(settings.Handicap));

    public static MoveDto ToDto(this Move move, int number) => new(number, move.Color, move.Point, move.Captured);

    public static ResultDto ToDto(this MatchResult result) =>
        new(result.Winner, result.Reason, result.Margin, result.BlackArea, result.WhiteArea);

    public static ScoreDto ToDto(this AreaScore score) => new(
        score.Black,
        score.White,
        score.BlackLead,
        string.Concat(score.Ownership.Select(owner => owner switch { Stone.Black => 'X', Stone.White => 'O', _ => '.' })));
}
