using GoRoom.Contracts;
using GoRoom.Engine;
using GoRoom.Server.Data;

namespace GoRoom.Server.Play;

/// <summary>把對局轉成要傳給用戶端的內容。</summary>
public static class GameView
{
    public static GameSnapshot Snapshot(GameInfo info, Match match, Stone you) => new(
        info,
        match.Revision,
        [.. match.Moves.Select((move, index) => move.ToDto(index + 1))],
        State(match),
        you,
        // 悔棋申請是對局者之間的訊息，觀戰者不可得知。
        you == Stone.Empty ? Stone.Empty : match.PendingUndoBy);

    public static GameStateDto State(Match match) => new(
        match.Phase,
        match.ToPlay,
        match.TurnId,
        match.MarksVersion,
        Side(match, Stone.Black),
        Side(match, Stone.White),
        [.. match.DeadStones.Order()],
        match.Phase == MatchPhase.Scoring || match.Result?.Reason == EndReason.Score ? match.Score().ToDto() : null,
        match.Result?.ToDto());

    private static SideDto Side(Match match, Stone color)
    {
        var clock = match.ReadClock(color);
        return new SideDto(
            new ClockDto((long)clock.Main.TotalMilliseconds, clock.Periods, (long)clock.PeriodLeft.TotalMilliseconds),
            color == Stone.Black ? match.CapturedByBlack : match.CapturedByWhite,
            match.IsConnected(color),
            match.HasConfirmed(color));
    }
}
