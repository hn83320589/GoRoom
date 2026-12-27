using GoRoom.Contracts;
using GoRoom.Engine;

namespace GoRoom.Bot;

/// <summary>
/// 機器人自己維護的盤面：只取用伺服器的手順，提子由本地引擎重新計算，並與伺服器的提子比對。
/// </summary>
public sealed class LocalGame(GameInfo info)
{
    private GoGame _game = NewGame(info);

    public int MoveCount => _game.Moves.Count;

    public Stone ToPlay => _game.ToPlay;

    public void Rebuild(IReadOnlyList<MoveDto> moves)
    {
        _game = NewGame(info);
        foreach (var move in moves)
        {
            Apply(move);
        }
    }

    public void Apply(MoveDto move)
    {
        if (move.Number != MoveCount + 1 || move.Color != ToPlay)
        {
            throw new InvalidOperationException($"手順不連續：本地 {MoveCount} 手，收到第 {move.Number} 手。");
        }

        if (move.Point is not { } point)
        {
            _game.Pass();
            return;
        }

        if (_game.TryPlay(point) is { } error)
        {
            throw new InvalidOperationException($"伺服器接受了本地判定為 {error} 的第 {move.Number} 手。");
        }

        if (!_game.Moves[^1].Captured.SequenceEqual(move.Captured))
        {
            throw new InvalidOperationException($"第 {move.Number} 手的提子與伺服器不同。");
        }
    }

    /// <summary>隨機挑一個合法且不填自己單眼的點；沒有時為 null，代表虛手。</summary>
    public int? ChooseMove(Random random)
    {
        var board = _game.Board;

        // 手數上限只是保險，避免隨機對局無止盡互提。
        if (MoveCount > board.PointCount * 4)
        {
            return null;
        }

        var candidates = Enumerable.Range(0, board.PointCount)
            .Where(point => board[point] == Stone.Empty && !IsOwnEye(board, point))
            .ToArray();
        random.Shuffle(candidates);
        foreach (var point in candidates)
        {
            if (_game.Check(point) is null)
            {
                return point;
            }
        }

        return null;
    }

    /// <summary>與伺服器最終狀態比對；一致時回傳 null，否則說明差異。</summary>
    public string? Compare(GameSnapshot final)
    {
        // 伺服器盤面由它回報的手順與提子還原，不經過本地規則判定。
        var server = new Board(info.BoardSize);
        foreach (var stone in info.HandicapStones)
        {
            server[stone] = Stone.Black;
        }

        foreach (var move in final.Moves)
        {
            if (move.Point is { } point)
            {
                server[point] = move.Color;
            }

            foreach (var captured in move.Captured)
            {
                server[captured] = Stone.Empty;
            }
        }

        if (!server.Cells.SequenceEqual(_game.Board.Cells))
        {
            return "最終盤面不同";
        }

        if ((final.State.Black.Captures, final.State.White.Captures) != (_game.CapturedByBlack, _game.CapturedByWhite))
        {
            return "提子數不同";
        }

        var score = AreaScorer.Score(_game.Board, final.State.DeadStones.ToHashSet(), info.Komi);
        return final.State.Score is { } remote && (remote.Black, remote.White) != (score.Black, score.White)
            ? "計分結果不同"
            : null;
    }

    private static GoGame NewGame(GameInfo info) => new(info.BoardSize, [.. info.HandicapStones]);

    private bool IsOwnEye(Board board, int point) =>
        board.NeighborsOf(point).All(neighbor => board[neighbor] == _game.ToPlay);
}
