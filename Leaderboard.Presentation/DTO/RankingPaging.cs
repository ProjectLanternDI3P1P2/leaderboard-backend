namespace Leaderboard.Presentation.DTO;

/// <summary>The page of the ranking asked for, from the <c>page</c> and <c>pageSize</c> parameters.</summary>
public sealed record RankingPaging
{
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
}
