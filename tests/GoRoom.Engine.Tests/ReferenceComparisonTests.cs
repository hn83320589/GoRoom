using GoRoom.Engine;
using GoRoom.Engine.Tests.Reference;

namespace GoRoom.Engine.Tests;

/// <summary>
/// 以固定種子產生隨機對局，與獨立撰寫的參考實作逐手比對。
/// 每一手都比對全盤每一點的合法性，而不只比對實際下的那一點。
/// </summary>
public class ReferenceComparisonTests
{
    private const int Seed = 20261227;
    private const int GameCount = 1_200;
    private static readonly int[] Sizes = [4, 5, 6, 7, 9];

    [Fact]
    public void 隨機對局與參考實作逐手一致()
    {
        var errors = new long[Enum.GetValues<ReferenceVerdict>().Length];

        Parallel.For(0, GameCount, gameIndex =>
        {
            foreach (var (verdict, count) in PlayAndCompare(gameIndex))
            {
                Interlocked.Add(ref errors[(int)verdict], count);
            }
        });

        // 確認隨機對局真的涵蓋到每一種拒絕原因，否則比對沒有意義。
        Assert.All(errors, count => Assert.True(count > 1_000, $"涵蓋次數不足：{string.Join(", ", errors)}"));
    }

    private static Dictionary<ReferenceVerdict, long> PlayAndCompare(int gameIndex)
    {
        var random = new Random(Seed + gameIndex);
        var size = Sizes[gameIndex % Sizes.Length];
        var game = new GoGame(size);
        var reference = new ReferenceGo(size);
        var seen = new Dictionary<ReferenceVerdict, long>();

        for (var ply = 0; ply < size * size * 3; ply++)
        {
            var context = $"種子 {Seed + gameIndex}、{size} 路、第 {ply + 1} 手";
            var legal = new List<int>();
            for (var point = 0; point < size * size; point++)
            {
                var actual = game.Check(point);
                var expected = reference.Check(point % size, point / size);
                Assert.True(ToVerdict(actual) == expected, $"{context}、點 {point}：引擎 {actual}，參考 {expected}");
                seen[expected] = seen.GetValueOrDefault(expected) + 1;
                if (actual is null)
                {
                    legal.Add(point);
                }
            }

            if (legal.Count == 0 || random.Next(40) == 0)
            {
                game.Pass();
                reference.Pass();
            }
            else
            {
                var point = legal[random.Next(legal.Count)];
                Assert.Null(game.TryPlay(point));
                Assert.Equal(ReferenceVerdict.Legal, reference.Play(point % size, point / size));
            }

            AssertSamePosition(game, reference, context);
        }

        return seen;
    }

    private static void AssertSamePosition(GoGame game, ReferenceGo reference, string context)
    {
        var board = game.Board;
        for (var point = 0; point < board.PointCount; point++)
        {
            var expected = reference.At(point % board.Size, point / board.Size);
            Assert.True((int)board[point] == expected, $"{context}、點 {point} 盤面不同");
        }

        Assert.True(
            (game.CapturedByBlack, game.CapturedByWhite) == (reference.CapturedByBlack, reference.CapturedByWhite),
            $"{context} 提子數不同");
        Assert.True((int)game.ToPlay == reference.ToPlay, $"{context} 輪到的一方不同");
    }

    private static ReferenceVerdict ToVerdict(MoveError? error) => error switch
    {
        null => ReferenceVerdict.Legal,
        MoveError.Occupied => ReferenceVerdict.Occupied,
        MoveError.Suicide => ReferenceVerdict.Suicide,
        MoveError.Superko => ReferenceVerdict.Superko,
        _ => throw new InvalidOperationException($"未預期的結果 {error}"),
    };
}
