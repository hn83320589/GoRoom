namespace GoRoom.Contracts;

public sealed record LoginRequest(string UserName, string Password);

public sealed record GameSummary(GameInfo Info, ResultDto Result, int MoveCount, DateTime StartedAt, DateTime EndedAt);

public sealed record GameSummaryPage(int Total, IReadOnlyList<GameSummary> Items);

public sealed record GameRecord(GameSummary Summary, IReadOnlyList<MoveDto> Moves, ScoreDto? Score, IReadOnlyList<int> DeadStones);
