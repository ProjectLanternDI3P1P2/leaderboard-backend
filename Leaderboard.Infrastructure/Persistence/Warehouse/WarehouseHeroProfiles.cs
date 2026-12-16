using Leaderboard.Infrastructure.ExternalServices;
using Microsoft.EntityFrameworkCore;

namespace Leaderboard.Infrastructure.Persistence.Warehouse;

internal sealed record WarehouseHeroProfiles(
    Dictionary<Guid, PlayerHeroProfile> Active,
    string[] Missing
)
{
    public static async Task<WarehouseHeroProfiles> ReadAsync(
        LeaderboardDbContext database,
        PlayerHeroProfilesClient player,
        CancellationToken token
    )
    {
        // Include zero-XP heroes and links retained by older or resumable generations.
        // Development also has synthetic IDs which are not Player heroes.
        var linkedIds = await database
            .HeroRankingSnapshots.Select(hero => hero.HeroId)
            .Union(
                database
                    .HeroRankings.Where(hero => hero.PlayerId != null || hero.PlayerName != null)
                    .Select(hero => hero.HeroId)
            )
            .ToListAsync(token);
        var ids = linkedIds
            .Where(id => Guid.TryParseExact(id, "D", out Guid guid) && guid != Guid.Empty)
            .ToDictionary(id => id, Guid.Parse);
        var profiles = await player.ReadAsync(ids.Values, token);
        return new(
            profiles,
            ids.Where(pair => !profiles.ContainsKey(pair.Value)).Select(pair => pair.Key).ToArray()
        );
    }
}
