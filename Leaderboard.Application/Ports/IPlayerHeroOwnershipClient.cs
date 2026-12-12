namespace Leaderboard.Application.Ports;

public interface IPlayerHeroOwnershipClient
{
    Task<HeroOwnership> CheckAsync(
        string externalUserId,
        Guid heroId,
        CancellationToken cancellationToken
    );
}

public enum HeroOwnership
{
    Denied,
    Owned,
    Unavailable,
}
