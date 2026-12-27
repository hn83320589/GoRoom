using System;
using System.Collections.Generic;

namespace GoRoom.Engine.Tests.Reference;

public enum ReferenceVerdict { Legal, Occupied, Suicide, Superko }

/// <summary>
/// 簡易、慢但明顯正確的圍棋規則參考實作，只供與正式引擎逐手比對。
/// 不找棋串、不算雜湊：以反覆傳播「有氣」標記判斷死活，歷史盤面存完整字串。
/// </summary>
public sealed class ReferenceGo
{
    private const int Empty = 0;
    private const int Black = 1;
    private const int White = 2;

    private readonly int _size;
    private readonly HashSet<string> _seenBoards = new(StringComparer.Ordinal);
    private int[,] _board;

    public ReferenceGo(int size, int firstPlayer = 1, IEnumerable<(int X, int Y)>? initialBlackStones = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        if (firstPlayer is not (Black or White))
        {
            throw new ArgumentOutOfRangeException(nameof(firstPlayer));
        }

        _size = size;
        _board = new int[size, size];
        foreach (var (x, y) in initialBlackStones ?? [])
        {
            _board[x, y] = Black;
        }

        ToPlay = firstPlayer;
        _seenBoards.Add(Describe(_board)); // 初始盤面也算出現過
    }

    public int ToPlay { get; private set; }

    public int CapturedByBlack { get; private set; }

    public int CapturedByWhite { get; private set; }

    public int At(int x, int y) => _board[x, y];

    public ReferenceVerdict Check(int x, int y) => Try(x, y).Verdict;

    public ReferenceVerdict Play(int x, int y)
    {
        var (verdict, after, captured) = Try(x, y);
        if (verdict != ReferenceVerdict.Legal)
        {
            return verdict;
        }

        _board = after;
        _seenBoards.Add(Describe(after));
        if (ToPlay == Black)
        {
            CapturedByBlack += captured;
        }
        else
        {
            CapturedByWhite += captured;
        }

        ToPlay = Opponent(ToPlay);
        return verdict;
    }

    public void Pass() => ToPlay = Opponent(ToPlay);

    private static int Opponent(int color) => color == Black ? White : Black;

    /// <summary>在盤面副本上試放，回傳判定、結果盤面與提子數，不改變任何狀態。</summary>
    private (ReferenceVerdict Verdict, int[,] After, int Captured) Try(int x, int y)
    {
        if (_board[x, y] != Empty)
        {
            return (ReferenceVerdict.Occupied, _board, 0);
        }

        var after = (int[,])_board.Clone();
        after[x, y] = ToPlay;

        // 先提對方無氣的子
        var captured = RemoveStonesWithoutLiberty(after, Opponent(ToPlay));

        // 提完後再看剛落下的子是否有氣（同串棋子的標記必然一致）
        if (!MarkStonesWithLiberty(after, ToPlay)[x, y])
        {
            return (ReferenceVerdict.Suicide, _board, 0);
        }

        return _seenBoards.Contains(Describe(after))
            ? (ReferenceVerdict.Superko, _board, 0)
            : (ReferenceVerdict.Legal, after, captured);
    }

    private int RemoveStonesWithoutLiberty(int[,] board, int color)
    {
        var alive = MarkStonesWithLiberty(board, color);
        var removed = 0;
        for (var y = 0; y < _size; y++)
        {
            for (var x = 0; x < _size; x++)
            {
                if (board[x, y] == color && !alive[x, y])
                {
                    board[x, y] = Empty;
                    removed++;
                }
            }
        }

        return removed;
    }

    /// <summary>
    /// 標記指定顏色中有氣的棋子：相鄰空點者有氣，與有氣同色子相鄰者也有氣。
    /// 整盤反覆掃描，直到某一輪沒有新增標記為止。
    /// </summary>
    private bool[,] MarkStonesWithLiberty(int[,] board, int color)
    {
        var marked = new bool[_size, _size];
        bool changed;
        do
        {
            changed = false;
            for (var y = 0; y < _size; y++)
            {
                for (var x = 0; x < _size; x++)
                {
                    if (board[x, y] != color || marked[x, y])
                    {
                        continue;
                    }

                    if (GivesLiberty(x - 1, y) || GivesLiberty(x + 1, y)
                        || GivesLiberty(x, y - 1) || GivesLiberty(x, y + 1))
                    {
                        marked[x, y] = true;
                        changed = true;
                    }
                }
            }
        }
        while (changed);

        return marked;

        // 只有同色子會被標記，所以 marked 為真即代表「有氣的同色子」
        bool GivesLiberty(int x, int y) =>
            x >= 0 && x < _size && y >= 0 && y < _size
            && (board[x, y] == Empty || marked[x, y]);
    }

    /// <summary>把整個盤面寫成字串，逐列由左至右。</summary>
    private string Describe(int[,] board)
    {
        var text = new char[_size * _size];
        for (var y = 0; y < _size; y++)
        {
            for (var x = 0; x < _size; x++)
            {
                text[(y * _size) + x] = ".XO"[board[x, y]];
            }
        }

        return new string(text);
    }
}
