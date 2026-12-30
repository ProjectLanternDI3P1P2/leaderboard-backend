using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Application.Ports;
using Leaderboard.Domain.ValueObjects;
using Leaderboard.Presentation.Authorization;
using Leaderboard.Presentation.DTO;
using Microsoft.AspNetCore.Mvc;

namespace Leaderboard.Presentation.Controllers;

[ApiController]
[Route("api/leaderboard/v1")]
public sealed class HeroRankingController(
    IHeroRankingQueries queries,
    IPlayerHeroOwnershipClient ownership,
    IPlayerIdentityClient identities,
    IHeroVisualReader? visuals = null
) : ControllerBase
{
    private const string UserIdHeader = RequireRoleAttribute.UserIdHeader;

    [HttpGet("heroes")]
    public async Task<IActionResult> GetHeroes(
        [FromQuery] RankingPaging paging,
        CancellationToken cancellationToken,
        [FromQuery(Name = "class")] string? heroClass = null,
        [FromQuery] string period = "all-time",
        [FromQuery] string? search = null,
        [FromQuery] string sort = RankingCatalogue.Score,
        [FromHeader(Name = UserIdHeader)] string? authenticatedPlayer = null,
        [FromQuery] bool includeVisuals = false
    )
    {
        if (string.IsNullOrWhiteSpace(authenticatedPlayer))
            return Unauthorized();
        if (
            ValidateRankingRequest(heroClass, period, sort, paging.Page, paging.PageSize) is
            { } validationError
        )
            return BadRequest(validationError);

        var identity = await identities.ResolveAsync(authenticatedPlayer, cancellationToken);
        if (!identity.IsAvailable)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);

        var result = await queries.GetPageAsync(
            new HeroRankingRequest(
                identity.PlayerId?.ToString("D"),
                heroClass,
                period,
                search,
                sort,
                paging.Page,
                paging.PageSize
            ),
            cancellationToken
        );

        if (!includeVisuals || visuals is null)
            return Ok(result);

        var looks = await visuals.ReadAsync(
            result.Entries.Concat(result.Me).Select(entry => entry.HeroId),
            cancellationToken
        );
        return Ok(
            result with
            {
                Entries = WithVisuals(result.Entries, looks),
                Me = WithVisuals(result.Me, looks),
            }
        );
    }

    [HttpGet("public")]
    public async Task<IActionResult> GetPublic(
        CancellationToken cancellationToken,
        [FromQuery(Name = "class")] string? heroClass = null,
        [FromQuery] string period = "all-time",
        [FromQuery] string? search = null,
        [FromQuery] string sort = RankingCatalogue.Score,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] bool includeVisuals = false
    )
    {
        if (ValidateRankingRequest(heroClass, period, sort, page, pageSize) is { } validationError)
            return BadRequest(validationError);

        var result = await queries.GetPublicAsync(
            heroClass,
            period,
            search,
            sort,
            page,
            pageSize,
            cancellationToken
        );
        if (!includeVisuals || visuals is null)
            return Ok(result);

        var entries = result
            .Entries.Concat(result.Podium)
            .Concat(result.Top)
            .Concat(
                result.LeadersByClass.Select(leader => leader.Entry).OfType<HeroRankingEntry>()
            );
        var looks = await visuals.ReadAsync(
            entries.Select(entry => entry.HeroId),
            cancellationToken
        );
        return Ok(
            result with
            {
                Entries = WithVisuals(result.Entries, looks),
                Podium = WithVisuals(result.Podium, looks),
                Top = WithVisuals(result.Top, looks),
                LeadersByClass = result
                    .LeadersByClass.Select(leader =>
                        leader.Entry is { } entry
                            ? leader with
                            {
                                Entry = entry with
                                {
                                    Visual = looks.GetValueOrDefault(entry.HeroId),
                                },
                            }
                            : leader
                    )
                    .ToArray(),
            }
        );
    }

    private static HeroRankingEntry[] WithVisuals(
        IEnumerable<HeroRankingEntry> entries,
        IReadOnlyDictionary<string, HeroVisual> looks
    ) =>
        entries
            .Select(entry => entry with { Visual = looks.GetValueOrDefault(entry.HeroId) })
            .ToArray();

    [HttpGet("public/players/{reference}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<IActionResult> GetPublicPlayerProfile(
        string reference,
        CancellationToken cancellationToken,
        [FromQuery] string? heroId = null,
        [FromQuery] string? outcome = null,
        [FromQuery] string? party = null,
        [FromQuery] int page = 1,
        [FromQuery] bool includeVisuals = false
    )
    {
        if (string.Equals(reference, "me", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult<IActionResult>(NotFound());
        return ReadProfileAsync(
            reference,
            heroId,
            outcome,
            party,
            page,
            cancellationToken,
            includeVisuals
        );
    }

    [HttpGet("players/{playerId}/profile")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetPlayerProfile(
        string playerId,
        CancellationToken cancellationToken,
        [FromQuery] string? heroId = null,
        [FromQuery] string? outcome = null,
        [FromQuery] string? party = null,
        [FromQuery] int page = 1,
        [FromHeader(Name = UserIdHeader)] string? authenticatedPlayer = null,
        [FromQuery] bool includeVisuals = false
    )
    {
        if (string.IsNullOrWhiteSpace(authenticatedPlayer))
            return Unauthorized();
        if (playerId == "me")
        {
            var identity = await identities.ResolveAsync(authenticatedPlayer, cancellationToken);
            if (!identity.IsAvailable)
                return StatusCode(StatusCodes.Status503ServiceUnavailable);
            if (identity.PlayerId is not Guid owner)
                return NotFound();
            playerId = owner.ToString("D");
        }

        return await ReadProfileAsync(
            playerId,
            heroId,
            outcome,
            party,
            page,
            cancellationToken,
            includeVisuals
        );
    }

    private async Task<IActionResult> ReadProfileAsync(
        string playerId,
        string? heroId,
        string? outcome,
        string? party,
        int page,
        CancellationToken cancellationToken,
        bool includeVisuals = false
    )
    {
        if (
            page < 1
            || outcome is not (null or "victory" or "defeat" or "abandoned")
            || party is not (null or "solo" or "group")
            || heroId?.Length > 128
        )
            return BadRequest("Invalid history filter.");

        var result = await queries.GetProfileAsync(
            new ProfileRequest(playerId, heroId, outcome, page, party),
            cancellationToken
        );
        if (result.Unavailable)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (result.Profile is not { } profile)
            return NotFound();
        if (!includeVisuals || visuals is null || profile.IsDemo)
            return Ok(profile);

        var looks = await visuals.ReadAsync(
            profile.Heroes.Select(hero => hero.HeroId),
            cancellationToken
        );
        return Ok(
            profile with
            {
                Heroes = profile
                    .Heroes.Select(hero =>
                        hero with
                        {
                            Visual = looks.GetValueOrDefault(hero.HeroId),
                        }
                    )
                    .ToArray(),
            }
        );
    }

    [HttpGet("heroes/progress")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetHeroProgress(
        [FromQuery(Name = "heroId")] string[] heroIds,
        [FromHeader(Name = UserIdHeader)] string? authenticatedPlayer,
        CancellationToken cancellationToken,
        [FromQuery] Guid? runId = null
    )
    {
        if (string.IsNullOrWhiteSpace(authenticatedPlayer))
            return Unauthorized();
        if (heroIds.Length is < 1 or > 10)
            return BadRequest("Between 1 and 10 hero IDs are required.");
        if (runId == Guid.Empty)
            return BadRequest("Invalid run ID.");

        var ids = new List<Guid>();
        foreach (string heroId in heroIds)
        {
            if (!Guid.TryParse(heroId, out Guid id) || id == Guid.Empty)
                return BadRequest("Invalid hero ID.");
            ids.Add(id);
        }

        return Ok(await queries.GetProgressAsync(ids, cancellationToken, runId));
    }

    [HttpGet("heroes/{heroId}")]
    public async Task<IActionResult> GetHero(
        string heroId,
        [FromHeader(Name = UserIdHeader)] string? authenticatedPlayer,
        CancellationToken cancellationToken,
        [FromQuery] bool includeVisuals = false
    )
    {
        if (string.IsNullOrWhiteSpace(authenticatedPlayer))
            return Unauthorized();
        HeroRankingDetail? detail = await queries.GetDetailAsync(heroId, cancellationToken);
        if (detail is null)
            return NotFound();
        var identity = await identities.ResolveAsync(authenticatedPlayer, cancellationToken);
        if (!identity.IsAvailable)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);

        var looks =
            includeVisuals && visuals is not null && !detail.IsDemo
                ? await visuals.ReadAsync([heroId], cancellationToken)
                : null;

        return Ok(
            detail with
            {
                Visual = looks?.GetValueOrDefault(heroId),
                PlayerId =
                    identity.PlayerId is Guid owner && detail.PlayerId == owner.ToString("D")
                        ? "me"
                        : null,
            }
        );
    }

    [HttpGet("players/me/heroes/{heroId:guid}/statistics/explorer")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetExplorer(
        Guid heroId,
        CancellationToken token,
        [FromQuery] int category = 1,
        [FromQuery] string locale = "en"
    )
    {
        var subjects = Request.Headers[UserIdHeader];
        if (subjects.Count != 1 || string.IsNullOrWhiteSpace(subjects[0]))
            return Unauthorized();
        // Accept the legacy locale query so older clients can read the English catalogue.
        if (
            heroId == Guid.Empty
            || category is < 1 or > StatisticsRequest.CategoryCount
            || locale is not ("en" or "fr")
        )
            return BadRequest();

        string subject = subjects[0]!;
        var access = await ownership.CheckAsync(subject, heroId, token);
        if (access.Ownership != HeroOwnership.Owned)
            return StatusCode(
                access.Ownership == HeroOwnership.Denied
                    ? StatusCodes.Status403Forbidden
                    : StatusCodes.Status503ServiceUnavailable
            );
        var identity = await identities.ResolveAsync(subject, token);
        if (!identity.IsAvailable)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (identity.PlayerId is not Guid owner || owner == Guid.Empty)
            return StatusCode(StatusCodes.Status403Forbidden);
        return Ok(
            await queries.GetExplorerAsync(new StatisticsRequest(owner, heroId, category), token)
        );
    }

    [HttpGet("players/me/wallet-statistics")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<IActionResult> GetWalletStatistics(CancellationToken token) =>
        ReadPlayerAsync(queries.GetWalletStatisticsAsync, token);

    [HttpGet("players/me/achievements")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<IActionResult> GetPlayerAchievements(CancellationToken token) =>
        ReadPlayerAsync(queries.GetPlayerAchievementsAsync, token);

    private async Task<IActionResult> ReadPlayerAsync<T>(
        Func<Guid, CancellationToken, Task<T>> read,
        CancellationToken token
    )
    {
        var subjects = Request.Headers["X-User-Id"];
        if (subjects.Count != 1 || string.IsNullOrWhiteSpace(subjects[0]))
            return Unauthorized();
        var identity = await identities.ResolveAsync(subjects[0]!, token);
        if (!identity.IsAvailable)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (identity.PlayerId is not Guid owner || owner == Guid.Empty)
            return StatusCode(StatusCodes.Status403Forbidden);
        return Ok(await read(owner, token));
    }

    [HttpGet("players/{playerId}/heroes/{heroId}/statistics")]
    public Task<IActionResult> GetHeroStatistics(
        string playerId,
        string heroId,
        [FromHeader(Name = UserIdHeader)] string? authenticatedPlayer,
        CancellationToken cancellationToken
    ) =>
        ReadOwnedAsync(
            playerId,
            heroId,
            authenticatedPlayer,
            (id, _, ct) => queries.GetStatisticsAsync(id, ct),
            cancellationToken
        );

    [HttpGet("players/{playerId}/heroes/{heroId}/achievements")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<IActionResult> GetHeroAchievements(
        string playerId,
        string heroId,
        [FromHeader(Name = UserIdHeader)] string? authenticatedPlayer,
        CancellationToken cancellationToken
    ) =>
        ReadOwnedAsync(
            playerId,
            heroId,
            authenticatedPlayer,
            queries.GetAchievementsAsync,
            cancellationToken
        );

    private async Task<IActionResult> ReadOwnedAsync<T>(
        string playerId,
        string heroId,
        string? authenticatedPlayer,
        Func<string, string?, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(authenticatedPlayer))
            return Unauthorized();
        if (playerId != "me" && playerId != authenticatedPlayer)
            return StatusCode(StatusCodes.Status403Forbidden);
        if (!Guid.TryParse(heroId, out Guid playerHeroId) || playerHeroId == Guid.Empty)
            return StatusCode(StatusCodes.Status403Forbidden);

        var access = await ownership.CheckAsync(
            authenticatedPlayer,
            playerHeroId,
            cancellationToken
        );
        return access.Ownership switch
        {
            HeroOwnership.Owned => Ok(
                await read(playerHeroId.ToString("D"), access.ClassCode, cancellationToken)
            ),
            HeroOwnership.Denied => StatusCode(StatusCodes.Status403Forbidden),
            _ => StatusCode(StatusCodes.Status503ServiceUnavailable),
        };
    }

    private static string? ValidateRankingRequest(
        string? heroClass,
        string period,
        string sort,
        int page,
        int pageSize
    )
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return "Invalid pagination.";
        if (heroClass is not null && heroClass is not ("warrior" or "shaman" or "mage"))
            return "Unknown hero class.";
        if (period is not ("all-time" or "season" or "week"))
            return "Unknown period.";
        if (!RankingCatalogue.IsSortable(sort))
            return "Unknown sort.";
        return null;
    }
}
