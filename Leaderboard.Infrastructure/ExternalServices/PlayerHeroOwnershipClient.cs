using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Leaderboard.Application.Ports;

namespace Leaderboard.Infrastructure.ExternalServices;

public sealed class PlayerHeroOwnershipClient(HttpClient client) : IPlayerHeroOwnershipClient
{
    public async Task<HeroAccess> CheckAsync(
        string externalUserId,
        Guid heroId,
        CancellationToken cancellationToken
    )
    {
        if (client.BaseAddress is null)
            return new(HeroOwnership.Unavailable);

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/player/v1/me/heroes/{heroId:D}"
        );
        request.Headers.Add("X-User-Id", externalUserId);

        try
        {
            using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
            if (
                response.StatusCode
                is HttpStatusCode.Unauthorized
                    or HttpStatusCode.Forbidden
                    or HttpStatusCode.NotFound
                    or HttpStatusCode.Gone
            )
                return new(HeroOwnership.Denied);
            if (response.StatusCode != HttpStatusCode.OK)
                return new(HeroOwnership.Unavailable);

            PlayerHero? hero = await response.Content.ReadFromJsonAsync<PlayerHero>(
                cancellationToken
            );
            return hero?.Id == heroId
                ? new(HeroOwnership.Owned, hero.ClassCode)
                : new(HeroOwnership.Unavailable);
        }
        catch (HttpRequestException)
        {
            return new(HeroOwnership.Unavailable);
        }
        catch (JsonException)
        {
            return new(HeroOwnership.Unavailable);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(HeroOwnership.Unavailable);
        }
    }

    private sealed record PlayerHero(Guid Id, string? ClassCode);
}
