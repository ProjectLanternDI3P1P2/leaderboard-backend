namespace Leaderboard.Application.Ports;

public interface IPlayerIdentityClient
{
    Task<PlayerIdentity> ResolveAsync(string externalUserId, CancellationToken cancellationToken);
}

/// <summary>A known account may have no Player record yet. A failed lookup is a separate outcome.</summary>
public readonly record struct PlayerIdentity(bool IsAvailable, Guid? PlayerId);
