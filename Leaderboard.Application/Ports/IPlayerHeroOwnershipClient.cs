namespace Leaderboard.Application.Ports;

public interface IPlayerHeroOwnershipClient
{
    Task<HeroAccess> CheckAsync(
        string externalUserId,
        Guid heroId,
        CancellationToken cancellationToken
    );
}

public sealed record HeroAccess(HeroOwnership Ownership, string? ClassCode = null);

public enum HeroOwnership
{
    Denied,
    Owned,
    Unavailable,
}
