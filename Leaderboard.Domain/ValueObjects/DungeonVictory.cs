namespace Leaderboard.Domain.ValueObjects;

public sealed record DungeonVictory(
    Guid HeroId,
    Guid PlayerId,
    Guid RunId,
    Guid SessionId,
    Guid SourceMessageId,
    DateTimeOffset OccurredAt
);
