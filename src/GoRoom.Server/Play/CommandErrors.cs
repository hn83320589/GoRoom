using GoRoom.Contracts;
using GoRoom.Engine;

namespace GoRoom.Server.Play;

/// <summary>錯誤代碼與給使用者看的說明。</summary>
public static class CommandErrors
{
    public static readonly CommandResult GameNotFound = new(false, "GameNotFound", "找不到這盤對局");
    public static readonly CommandResult NotAPlayer = new(false, "NotAPlayer", "觀戰者不能操作對局");
    public static readonly CommandResult Restarting = new(false, "Restarting", "伺服器正在重新啟動，請稍候");
    public static readonly CommandResult StorageFailed = new(false, "StorageFailed", "伺服器無法保存這個操作，請再試一次");

    public static CommandResult From(MatchError error) => new(false, error.ToString(), error switch
    {
        MatchError.NotYourTurn => "還沒輪到你",
        MatchError.StaleTurn => "盤面已經變動，請依目前盤面重新操作",
        MatchError.StaleMarks => "對方剛更動死子標記，請重新確認",
        MatchError.WrongPhase => "目前階段不能進行這個操作",
        MatchError.GameOver => "對局已經結束",
        MatchError.OutOfBoard => "不在棋盤範圍內",
        MatchError.Occupied => "此處已有棋子",
        MatchError.Suicide => "禁入點",
        MatchError.Superko => "全局同形",
        MatchError.NoStoneThere => "此處沒有棋子",
        MatchError.NothingToUndo => "還沒有可以悔的棋",
        MatchError.UndoAlreadyRequested => "這一手已經申請過悔棋",
        MatchError.NoPendingUndo => "目前沒有待回應的悔棋申請",
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, null),
    });
}
