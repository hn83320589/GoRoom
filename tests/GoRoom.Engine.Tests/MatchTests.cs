using GoRoom.Engine;
using Microsoft.Extensions.Time.Testing;

namespace GoRoom.Engine.Tests;

public class MatchTests
{
    private static readonly TimeSettings OneMinuteAndThreePeriods =
        new(TimeSpan.FromMinutes(1), 3, TimeSpan.FromSeconds(30));

    private readonly FakeTimeProvider _time = new();

    // ---- 棋鐘 ----

    [Fact]
    public void 一手想119秒後剩兩次讀秒()
    {
        var match = NewMatch();
        Advance(119);

        Assert.Null(match.Play(Stone.Black, match.TurnId, 0));

        Assert.Equal(new ClockReading(TimeSpan.Zero, 2, TimeSpan.FromSeconds(30)), match.ReadClock(Stone.Black));
    }

    [Fact]
    public void 想滿150秒判超時負()
    {
        var match = NewMatch();
        Advance(149.999);
        Assert.False(match.Settle());

        Advance(0.001);

        Assert.True(match.Settle());
        Assert.Equal(new MatchResult(Stone.White, EndReason.Timeout), match.Result);
        Assert.Equal(0, match.ReadClock(Stone.Black).Periods);
    }

    [Fact]
    public void 逾時後才送達的落子不被接受()
    {
        var match = NewMatch();
        Advance(150);

        // 沒有任何計時器先呼叫 Settle，落子本身就必須判定逾時。
        Assert.Equal(MatchError.GameOver, match.Play(Stone.Black, match.TurnId, 0));
        Assert.Equal(EndReason.Timeout, match.Result!.Reason);
        Assert.Empty(match.Moves);
    }

    [Fact]
    public void 只有輪到的一方在消耗時間()
    {
        var match = NewMatch();
        Advance(10);
        Play(match, 0);
        Advance(20);

        Assert.Equal(TimeSpan.FromSeconds(50), match.ReadClock(Stone.Black).Main);
        Assert.Equal(TimeSpan.FromSeconds(40), match.ReadClock(Stone.White).Main);
    }

    [Fact]
    public void 下一個截止點為棋鐘與斷線中較早者()
    {
        var match = NewMatch();
        Assert.Equal(TimeSpan.FromSeconds(150), match.UntilNextDeadline());

        Play(match, 0);
        match.SetConnected(Stone.Black, false);
        Advance(100);
        Play(match, 1);

        // 黑方棋鐘還有 150 秒，但斷線只剩 80 秒。
        Assert.Equal(TimeSpan.FromSeconds(80), match.UntilNextDeadline());
    }

    // ---- 斷線 ----

    [Fact]
    public void 斷線2分59秒後重連可以繼續()
    {
        var match = NewMatch(LongTime);
        match.SetConnected(Stone.White, false);
        Advance(179);

        match.SetConnected(Stone.White, true);
        Advance(600);

        Assert.False(match.Settle());
        Assert.Equal(MatchPhase.Playing, match.Phase);
    }

    [Fact]
    public void 連續斷線滿3分鐘判負()
    {
        var match = NewMatch(LongTime);
        match.SetConnected(Stone.White, false);
        Advance(180);

        // 剛好滿 3 分鐘才重連，仍然判負。
        match.SetConnected(Stone.White, true);

        Assert.Equal(new MatchResult(Stone.Black, EndReason.Disconnect), match.Result);
    }

    [Fact]
    public void 斷線時間不跨次累計()
    {
        var match = NewMatch(LongTime);
        for (var i = 0; i < 3; i++)
        {
            match.SetConnected(Stone.Black, false);
            Advance(120);
            match.SetConnected(Stone.Black, true);
        }

        Assert.Equal(MatchPhase.Playing, match.Phase);
    }

    [Fact]
    public void 雙方斷線時先滿者判負()
    {
        var match = NewMatch(LongTime);
        match.SetConnected(Stone.White, false);
        Advance(1);
        match.SetConnected(Stone.Black, false);

        // 結算延遲到雙方都已過期，仍以先滿者判負。
        Advance(600);
        match.Settle();

        Assert.Equal(new MatchResult(Stone.Black, EndReason.Disconnect), match.Result);
    }

    [Fact]
    public void 雙方斷線時間完全相同為無勝負()
    {
        var match = NewMatch(LongTime);
        match.SetConnected(Stone.White, false);
        match.SetConnected(Stone.Black, false);
        Advance(180);
        match.Settle();

        Assert.Equal(new MatchResult(Stone.Empty, EndReason.Void), match.Result);
    }

    [Fact]
    public void 棋鐘比斷線先到期時判超時()
    {
        var match = NewMatch();
        match.SetConnected(Stone.White, false);
        Advance(600);
        match.Settle();

        // 黑方 150 秒超時，早於白方 180 秒斷線判負。
        Assert.Equal(new MatchResult(Stone.White, EndReason.Timeout), match.Result);
    }

    [Fact]
    public void 點目階段斷線滿3分鐘同樣判負()
    {
        var match = NewScoringMatch();
        match.SetConnected(Stone.Black, false);
        Advance(180);
        match.Settle();

        Assert.Equal(new MatchResult(Stone.White, EndReason.Disconnect), match.Result);
    }

    // ---- 落子與輪次 ----

    [Fact]
    public void 非輪到的一方不能落子()
    {
        var match = NewMatch();

        Assert.Equal(MatchError.NotYourTurn, match.Play(Stone.White, match.TurnId, 0));
        Assert.Equal(MatchError.NotYourTurn, match.Pass(Stone.White, match.TurnId));
    }

    [Fact]
    public void 過期輪次的落子會被拒絕()
    {
        var match = NewMatch();
        var staleTurn = match.TurnId;
        Play(match, 0);
        Play(match, 1);

        Assert.Equal(MatchError.StaleTurn, match.Play(Stone.Black, staleTurn, 2));
    }

    [Fact]
    public void 不合法的落子不改變狀態也不換手()
    {
        var match = NewMatch();
        Play(match, 0);
        var revision = match.Revision;

        Assert.Equal(MatchError.Occupied, match.Play(Stone.White, match.TurnId, 0));
        Assert.Equal(revision, match.Revision);
        Assert.Equal(Stone.White, match.ToPlay);
    }

    [Fact]
    public void 對方斷線不會使合法的落子過期()
    {
        var match = NewMatch();
        var turn = match.TurnId;
        match.SetConnected(Stone.White, false);

        Assert.Null(match.Play(Stone.Black, turn, 0));
    }

    [Fact]
    public void 認輸由對方獲勝()
    {
        var match = NewMatch();

        Assert.Null(match.Resign(Stone.White));
        Assert.Equal(new MatchResult(Stone.Black, EndReason.Resignation), match.Result);
        Assert.Equal(MatchError.GameOver, match.Resign(Stone.Black));
    }

    // ---- 點目 ----

    [Fact]
    public void 連續兩次虛手進入點目且棋鐘停止()
    {
        var match = NewScoringMatch();
        var before = match.ReadClock(Stone.Black);
        Advance(3600);

        Assert.False(match.Settle());
        Assert.Equal(MatchPhase.Scoring, match.Phase);
        Assert.Equal(before, match.ReadClock(Stone.Black));
        Assert.Equal(MatchError.WrongPhase, match.Play(Stone.Black, match.TurnId, 5));
    }

    [Fact]
    public void 不連續的虛手不進入點目()
    {
        var match = NewMatch();
        Pass(match);
        Play(match, 0);
        Pass(match);

        Assert.Equal(MatchPhase.Playing, match.Phase);
    }

    [Fact]
    public void 更動死子標記會取消雙方確認()
    {
        var match = NewScoringMatch();
        Assert.Null(match.Confirm(Stone.Black, match.MarksVersion));
        Assert.True(match.HasConfirmed(Stone.Black));

        Assert.Null(match.MarkDead(0, true));

        Assert.False(match.HasConfirmed(Stone.Black));
        Assert.False(match.HasConfirmed(Stone.White));
        Assert.Equal(MatchPhase.Scoring, match.Phase);
    }

    [Fact]
    public void 針對舊標記的確認無效()
    {
        var match = NewScoringMatch();
        var seen = match.MarksVersion;
        Assert.Null(match.Confirm(Stone.Black, seen));
        match.MarkDead(0, true);
        Assert.Null(match.Confirm(Stone.Black, match.MarksVersion));

        // 白方按下確認時，看到的還是更動前的標記。
        Assert.Equal(MatchError.StaleMarks, match.Confirm(Stone.White, seen));
        Assert.Equal(MatchPhase.Scoring, match.Phase);
    }

    [Fact]
    public void 雙方確認後計分結束()
    {
        var match = NewScoringMatch();
        match.Confirm(Stone.Black, match.MarksVersion);
        match.Confirm(Stone.White, match.MarksVersion);

        // 盤上黑白各一子，其餘空點同時相鄰雙方，不計。
        Assert.Equal(new MatchResult(Stone.White, EndReason.Score, 7.5m, 1, 1), match.Result);
    }

    [Fact]
    public void 標記以整串為單位且可以取消()
    {
        var match = NewMatch();
        Play(match, 0);
        Play(match, 40);
        Play(match, 1);
        Pass(match);
        Pass(match);

        match.MarkDead(1, true);
        Assert.Equal([0, 1], match.DeadStones.Order());

        match.MarkDead(0, false);
        Assert.Empty(match.DeadStones);
        Assert.Equal(MatchError.NoStoneThere, match.MarkDead(80, true));
    }

    [Fact]
    public void 重複標為相同狀態不會抵銷也不會取消確認()
    {
        var match = NewScoringMatch();
        match.MarkDead(0, true);
        match.Confirm(Stone.Black, match.MarksVersion);
        var revision = match.Revision;

        Assert.Null(match.MarkDead(0, true));

        Assert.Equal([0], match.DeadStones);
        Assert.True(match.HasConfirmed(Stone.Black));
        Assert.Equal(revision, match.Revision);
    }

    [Fact]
    public void 繼續對局由輪到的一方接著下且標記清空()
    {
        var match = NewScoringMatch();
        match.MarkDead(0, true);
        match.Confirm(Stone.Black, match.MarksVersion);

        Assert.Null(match.Resume());

        Assert.Equal(MatchPhase.Playing, match.Phase);
        Assert.Equal(Stone.Black, match.ToPlay);
        Assert.Empty(match.DeadStones);
        Assert.False(match.HasConfirmed(Stone.Black));

        // 需要再次連續兩次虛手才會回到點目。
        Pass(match);
        Assert.Equal(MatchPhase.Playing, match.Phase);
        Pass(match);
        Assert.Equal(MatchPhase.Scoring, match.Phase);
    }

    [Fact]
    public void 繼續對局後棋鐘重新走動()
    {
        var match = NewScoringMatch();
        match.Resume();
        Advance(150);

        Assert.True(match.Settle());
        Assert.Equal(EndReason.Timeout, match.Result!.Reason);
    }

    // ---- 悔棋 ----

    [Fact]
    public void 輪到對方時悔棋退一手()
    {
        var match = NewMatch();
        Play(match, 0);

        Assert.Null(match.RequestUndo(Stone.Black));
        Assert.Null(match.RespondUndo(Stone.White, true));

        Assert.Empty(match.Moves);
        Assert.Equal(Stone.Black, match.ToPlay);
    }

    [Fact]
    public void 輪到自己時悔棋退兩手()
    {
        var match = NewMatch();
        Play(match, 0);
        Play(match, 1);
        Play(match, 2);
        Play(match, 3);

        match.RequestUndo(Stone.Black);
        match.RespondUndo(Stone.White, true);

        Assert.Equal([0, 1], match.Moves.Select(move => move.Point!.Value));
        Assert.Equal(Stone.Black, match.ToPlay);
    }

    [Fact]
    public void 拒絕悔棋後盤面不變且同一輪不能再申請()
    {
        var match = NewMatch();
        Play(match, 0);
        match.RequestUndo(Stone.Black);
        match.RespondUndo(Stone.White, false);

        Assert.Single(match.Moves);
        Assert.Equal(MatchError.UndoAlreadyRequested, match.RequestUndo(Stone.Black));
    }

    [Fact]
    public void 申請者不能自己同意悔棋()
    {
        var match = NewMatch();
        Play(match, 0);
        match.RequestUndo(Stone.Black);

        Assert.Equal(MatchError.NoPendingUndo, match.RespondUndo(Stone.Black, true));
    }

    [Fact]
    public void 沒有下過棋時不能悔棋()
    {
        var match = NewMatch();
        Assert.Equal(MatchError.NothingToUndo, match.RequestUndo(Stone.Black));

        Play(match, 0);
        Assert.Equal(MatchError.NothingToUndo, match.RequestUndo(Stone.White));
    }

    [Fact]
    public void 對方落子後悔棋申請自動取消()
    {
        var match = NewMatch();
        Play(match, 0);
        match.RequestUndo(Stone.Black);
        Play(match, 1);

        Assert.Equal(Stone.Empty, match.PendingUndoBy);
        Assert.Equal(MatchError.NoPendingUndo, match.RespondUndo(Stone.White, true));
    }

    [Fact]
    public void 悔棋申請不改變公開版本號()
    {
        var match = NewMatch();
        Play(match, 0);
        var revision = match.Revision;

        match.RequestUndo(Stone.Black);
        match.RespondUndo(Stone.White, false);

        // 否則觀戰者會從版本跳號得知有人申請悔棋。
        Assert.Equal(revision, match.Revision);
    }

    [Fact]
    public void 悔棋後雙方已消耗的時間都不退還()
    {
        var match = NewMatch();
        Advance(10);
        Play(match, 0);
        Advance(20);
        match.RequestUndo(Stone.Black);
        match.RespondUndo(Stone.White, true);

        Assert.Equal(TimeSpan.FromSeconds(50), match.ReadClock(Stone.Black).Main);
        Assert.Equal(TimeSpan.FromSeconds(40), match.ReadClock(Stone.White).Main);
    }

    [Fact]
    public void 不能以悔棋刷新讀秒()
    {
        var match = NewMatch();
        Play(match, 0);
        Play(match, 1);
        Advance(60 + 25);
        match.RequestUndo(Stone.Black);
        match.RespondUndo(Stone.White, true);

        Assert.Equal(new ClockReading(TimeSpan.Zero, 3, TimeSpan.FromSeconds(5)), match.ReadClock(Stone.Black));
    }

    [Fact]
    public void 悔棋後提子數與同形歷史還原()
    {
        var match = KoMatch(out var retake);
        Assert.Equal(1, match.CapturedByBlack);
        Assert.Equal(MatchError.Superko, match.Play(Stone.White, match.TurnId, retake));

        match.RequestUndo(Stone.Black);
        match.RespondUndo(Stone.White, true);

        Assert.Equal(0, match.CapturedByBlack);
        Assert.Equal(Stone.Black, match.ToPlay);
        Assert.Null(match.Play(Stone.Black, match.TurnId, KoTake));
        Assert.Equal(MatchError.Superko, match.Play(Stone.White, match.TurnId, retake));
    }

    // ---- 保存與還原 ----

    [Fact]
    public void 還原後停機時間不計入棋鐘與斷線()
    {
        var match = NewMatch();
        Advance(10);
        Play(match, 0);
        match.SetConnected(Stone.Black, false);
        Advance(20);
        var saved = match.Export();

        Advance(86_400);
        var restored = Match.Restore(saved, _time);

        Assert.Equal(TimeSpan.FromSeconds(50), restored.ReadClock(Stone.Black).Main);
        Assert.Equal(TimeSpan.FromSeconds(40), restored.ReadClock(Stone.White).Main);
        Assert.False(restored.IsConnected(Stone.Black));
        Assert.Equal(TimeSpan.FromSeconds(130), restored.UntilNextDeadline());
    }

    [Fact]
    public void 還原後盤面手順提子與同形歷史相同()
    {
        var match = KoMatch(out var retake);
        var restored = Match.Restore(match.Export(), _time);

        Assert.Equal(match.Board.ToString(), restored.Board.ToString());
        Assert.Equal(match.CapturedByBlack, restored.CapturedByBlack);
        Assert.Equal(match.TurnId, restored.TurnId);
        Assert.Equal(MatchError.Superko, restored.Play(Stone.White, restored.TurnId, retake));
    }

    [Fact]
    public void 還原後點目狀態相同()
    {
        var match = NewScoringMatch();
        match.MarkDead(0, true);
        match.Confirm(Stone.Black, match.MarksVersion);
        var restored = Match.Restore(match.Export(), _time);

        Assert.Equal(MatchPhase.Scoring, restored.Phase);
        Assert.Equal([0], restored.DeadStones);
        Assert.True(restored.HasConfirmed(Stone.Black));
        Assert.Equal(match.MarksVersion, restored.MarksVersion);
    }

    [Fact]
    public void 讓子局白先且貼半目()
    {
        var match = new Match(new MatchSettings(19, 3, OneMinuteAndThreePeriods), _time);

        Assert.Equal(Stone.White, match.ToPlay);
        Assert.Equal(0.5m, match.Settings.Komi);
    }

    // ---- 輔助 ----

    private static readonly TimeSettings LongTime = new(TimeSpan.FromHours(1), 3, TimeSpan.FromSeconds(30));

    private const int KoTake = 1 * 9 + 2;

    private Match NewMatch(TimeSettings? time = null) =>
        new(new MatchSettings(9, 0, time ?? OneMinuteAndThreePeriods), _time);

    /// <summary>黑白各下一子後雙方虛手。</summary>
    private Match NewScoringMatch()
    {
        var match = NewMatch();
        Play(match, 0);
        Play(match, 40);
        Pass(match);
        Pass(match);
        return match;
    }

    /// <summary>下出一個單劫，最後一手為黑方在 (2,1) 提劫。</summary>
    private Match KoMatch(out int retake)
    {
        var match = NewMatch();
        (int X, int Y)[] moves = [(1, 0), (2, 0), (0, 1), (3, 1), (1, 2), (2, 2), (8, 8), (1, 1), (2, 1)];
        foreach (var (x, y) in moves)
        {
            Play(match, y * 9 + x);
        }

        retake = 1 * 9 + 1;
        return match;
    }

    private void Advance(double seconds) => _time.Advance(TimeSpan.FromSeconds(seconds));

    private static void Play(Match match, int point) =>
        Assert.Null(match.Play(match.ToPlay, match.TurnId, point));

    private static void Pass(Match match) => Assert.Null(match.Pass(match.ToPlay, match.TurnId));
}
