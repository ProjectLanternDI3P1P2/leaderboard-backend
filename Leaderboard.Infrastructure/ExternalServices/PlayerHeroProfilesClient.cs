using System.Net.Http.Json;

namespace Leaderboard.Infrastructure.ExternalServices;

public sealed class PlayerHeroProfilesClient(HttpClient client)
{
    public bool IsConfigured => client.BaseAddress is not null;

    public async Task<Dictionary<Guid, DateTimeOffset>> ReadDeparturesAsync(
        Guid sessionId,
        Guid runId,
        CancellationToken cancellationToken
    ) =>
        await client.GetFromJsonAsync<Dictionary<Guid, DateTimeOffset>>(
            $"/internal/game-sessions/{sessionId:D}/runs/{runId:D}/departures",
            cancellationToken
        ) ?? throw new InvalidDataException("Player returned no departure history.");

    public async Task<Dictionary<Guid, PlayerHeroProfile>> ReadAsync(
        IEnumerable<Guid> heroIds,
        CancellationToken cancellationToken
    )
    {
        Dictionary<Guid, PlayerHeroProfile> profiles = [];
        foreach (Guid[] batch in heroIds.Distinct().Chunk(100))
        {
            using HttpResponseMessage response = await client.PostAsJsonAsync(
                "/internal/hero-ranking-profiles",
                batch,
                cancellationToken
            );
            response.EnsureSuccessStatusCode();
            PlayerHeroProfile[] returned =
                await response.Content.ReadFromJsonAsync<PlayerHeroProfile[]>(cancellationToken)
                ?? throw new InvalidDataException("Player returned no hero profile response.");

            foreach (PlayerHeroProfile profile in returned)
            {
                if (
                    !batch.Contains(profile.HeroId)
                    || string.IsNullOrWhiteSpace(profile.Name)
                    || profile.Name.Length > 24
                    || profile.ClassCode is not ("warrior" or "shaman" or "mage")
                    || !profiles.TryAdd(profile.HeroId, profile)
                )
                    throw new InvalidDataException("Player returned an invalid hero profile.");
            }
        }

        return profiles;
    }
}

public sealed record PlayerHeroProfile(Guid HeroId, string Name, string ClassCode);
