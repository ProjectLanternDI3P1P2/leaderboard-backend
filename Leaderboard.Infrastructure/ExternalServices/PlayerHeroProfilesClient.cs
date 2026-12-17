using System.Net.Http.Json;

namespace Leaderboard.Infrastructure.ExternalServices;

public sealed class PlayerHeroProfilesClient(HttpClient client)
{
    public bool IsConfigured => client.BaseAddress is not null;

    public async Task<PublicPlayer?> ReadPublicPlayerAsync(
        string reference,
        CancellationToken token
    )
    {
        if (!IsConfigured)
            throw new HttpRequestException("Player API is unavailable.");
        bool byId = Guid.TryParseExact(reference, "D", out Guid playerId);
        if (byId ? playerId == Guid.Empty : !IsHandle(reference))
            return null;

        string path = byId ? playerId.ToString("D") : $"by-handle/{reference.ToLowerInvariant()}";
        using var response = await client.GetAsync(
            $"/api/player/v1/players/{path}/public-profile",
            token
        );
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;
        response.EnsureSuccessStatusCode();
        var profile = await response.Content.ReadFromJsonAsync<PublicPlayer>(token);
        if (
            profile is null
            || profile.PlayerId == Guid.Empty
            || !IsHandle(profile.PublicHandle)
            || (
                byId
                    ? profile.PlayerId != playerId
                    : !string.Equals(
                        profile.PublicHandle,
                        reference,
                        StringComparison.OrdinalIgnoreCase
                    )
            )
            || profile.Heroes is null
            || profile.Counters is null
            || profile.Heroes.Any(hero => hero.HeroId == Guid.Empty)
        )
            throw new InvalidDataException("Invalid Player profile.");
        return profile;
    }

    private static bool IsHandle(string? value) =>
        value is { Length: > 0 and <= 32 }
        && !string.Equals(value, "me", StringComparison.OrdinalIgnoreCase)
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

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
                    || (profile.PublicHandle is not null && !IsHandle(profile.PublicHandle))
                    || !profiles.TryAdd(profile.HeroId, profile)
                )
                    throw new InvalidDataException("Player returned an invalid hero profile.");
            }
        }

        return profiles;
    }
}

public sealed record PlayerHeroProfile(
    Guid HeroId,
    string Name,
    string ClassCode,
    string? PlayerName = null,
    string? PublicHandle = null
);

public sealed record PublicPlayer(
    Guid PlayerId,
    string DisplayName,
    string PublicHandle,
    int NewGamePlusLevel,
    PublicHero[] Heroes,
    PublicCounters Counters
);

public sealed record PublicHero(Guid HeroId, string Name, string ClassName, int Level);

public sealed record PublicCounters(int CompletedSessionCount);
