using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Application.Ports;
using Leaderboard.Presentation.Controllers;
using Leaderboard.Presentation.DTO;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace Leaderboard.Test.HeroRanking;

public sealed class HeroRankingControllerTests
{
    private const string OwnerId = "71c5d66f-9181-4f71-9ec8-45d961a9df03";
    private const string StatisticsHeroId = "1f1e7721-e9bc-4ac4-a53c-86952e8a889f";

    [Fact]
    public async Task Public_ranking_defaults_to_fifty_without_authentication()
    {
        var queries = new Mock<IHeroRankingQueries>();
        var ranking = new PublicHeroRanking(
            null,
            new RankingSeason("all-time", "All time", DateTimeOffset.UnixEpoch, null),
            0,
            [],
            [],
            [],
            1,
            50,
            []
        );
        queries
            .Setup(query =>
                query.GetPublicAsync(
                    null,
                    "all-time",
                    null,
                    "score",
                    1,
                    50,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(ranking);

        IActionResult result = await CreateController(queries.Object)
            .GetPublic(TestContext.Current.CancellationToken);

        Assert.Same(ranking, Assert.IsType<OkObjectResult>(result).Value);
    }

    [Fact]
    public async Task Public_ranking_enriches_visible_heroes_without_replacing_the_ranked_data()
    {
        var entry = new HeroRankingEntry(
            1,
            null,
            StatisticsHeroId,
            "Aster",
            "mage",
            7,
            42,
            1,
            0,
            null,
            null,
            "Ari",
            false
        );
        var ranking = new PublicHeroRanking(
            null,
            new RankingSeason("all-time", "All time", DateTimeOffset.UnixEpoch, null),
            1,
            [entry],
            [new ClassLeader("mage", entry)],
            [entry],
            1,
            50,
            [entry]
        );
        var look = new HeroVisual(
            new PublicHeroAppearance("male", 8, "bald", null),
            [new PublicHeroEquipmentItem("ARMOR", "Ward", "RARE")]
        );
        var queries = new Mock<IHeroRankingQueries>();
        queries
            .Setup(query =>
                query.GetPublicAsync(
                    null,
                    "all-time",
                    null,
                    "score",
                    1,
                    50,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(ranking);
        var reader = new Mock<IHeroVisualReader>();
        reader
            .Setup(client =>
                client.ReadAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(new Dictionary<string, HeroVisual> { [StatisticsHeroId] = look });
        var controller = new HeroRankingController(
            queries.Object,
            Mock.Of<IPlayerHeroOwnershipClient>(),
            Mock.Of<IPlayerIdentityClient>(),
            reader.Object
        );

        var result = await controller.GetPublic(
            TestContext.Current.CancellationToken,
            includeVisuals: true
        );

        var enriched = Assert.IsType<PublicHeroRanking>(
            Assert.IsType<OkObjectResult>(result).Value
        );
        Assert.Equal(entry with { Visual = look }, Assert.Single(enriched.Entries));
        Assert.Equal(look, Assert.Single(enriched.Podium).Visual);
        Assert.Equal(look, Assert.Single(enriched.LeadersByClass).Entry!.Visual);
    }

    [Theory]
    [InlineData(null, "all-time", "total-xp", 0, 50, "Invalid pagination.")]
    [InlineData(null, "all-time", "total-xp", 1, 101, "Invalid pagination.")]
    [InlineData("rogue", "all-time", "total-xp", 1, 50, "Unknown hero class.")]
    [InlineData(null, "unknown", "total-xp", 1, 50, "Unknown period.")]
    [InlineData(null, "all-time", "unknown", 1, 50, "Unknown sort.")]
    [InlineData(null, "all-time", "games_completed", 1, 50, "Unknown sort.")]
    public async Task Public_ranking_rejects_invalid_ranking_controls(
        string? heroClass,
        string period,
        string sort,
        int page,
        int pageSize,
        string expectedError
    )
    {
        IActionResult result = await CreateController(
                new Mock<IHeroRankingQueries>(MockBehavior.Strict).Object
            )
            .GetPublic(
                TestContext.Current.CancellationToken,
                heroClass,
                period,
                null,
                sort,
                page,
                pageSize
            );

        Assert.Equal(expectedError, Assert.IsType<BadRequestObjectResult>(result).Value);
    }

    [Fact]
    public async Task Public_ranking_passes_controls_without_authentication()
    {
        var queries = new Mock<IHeroRankingQueries>(MockBehavior.Strict);
        var ranking = new PublicHeroRanking(
            null,
            new RankingSeason("season-3", "Season 3", DateTimeOffset.UnixEpoch, null),
            0,
            [],
            [],
            [],
            2,
            10,
            []
        );
        queries
            .Setup(query =>
                query.GetPublicAsync(
                    "mage",
                    "season",
                    " Aster ",
                    "level",
                    2,
                    10,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(ranking);

        IActionResult result = await CreateController(queries.Object)
            .GetPublic(
                TestContext.Current.CancellationToken,
                "mage",
                "season",
                " Aster ",
                "level",
                2,
                10
            );

        Assert.Same(ranking, Assert.IsType<OkObjectResult>(result).Value);
    }

    [Fact]
    public async Task Heroes_without_identity_answer_unauthorized()
    {
        var controller = CreateController(Mock.Of<IHeroRankingQueries>());

        IActionResult result = await controller.GetHeroes(
            new RankingPaging(),
            TestContext.Current.CancellationToken
        );

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Theory]
    [InlineData("rogue", "all-time", "total-xp", 1)]
    [InlineData(null, "unknown", "total-xp", 1)]
    [InlineData(null, "all-time", "unknown", 1)]
    [InlineData(null, "all-time", "games_completed", 1)]
    [InlineData(null, "all-time", "total-xp", 0)]
    public async Task Heroes_with_invalid_filters_answer_bad_request(
        string? heroClass,
        string period,
        string sort,
        int page
    )
    {
        var controller = CreateController(Mock.Of<IHeroRankingQueries>());

        IActionResult result = await controller.GetHeroes(
            new RankingPaging { Page = page },
            TestContext.Current.CancellationToken,
            heroClass,
            period,
            null,
            sort,
            authenticatedPlayer: "player-1"
        );

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Theory]
    [InlineData(OwnerId)]
    [InlineData(null)]
    public async Task Heroes_use_the_resolved_owner_or_no_personal_ranks(string? owner)
    {
        var queries = new Mock<IHeroRankingQueries>();
        var page = new HeroRankingPage(
            null,
            "live",
            new RankingStatusDetail(),
            new RankingSeason("season-3", "Season 3", DateTimeOffset.UtcNow, null),
            1,
            50,
            0,
            [],
            []
        );
        queries
            .Setup(query =>
                query.GetPageAsync(
                    new HeroRankingRequest(owner, null, "all-time", null, "score", 1, 50),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(page);
        var controller = CreateController(queries.Object, identities: Lookup(owner));

        IActionResult result = await controller.GetHeroes(
            new RankingPaging(),
            TestContext.Current.CancellationToken,
            authenticatedPlayer: "keycloak-subject"
        );

        Assert.Same(page, Assert.IsType<OkObjectResult>(result).Value);
    }

    [Theory]
    [InlineData(OwnerId, "me")]
    [InlineData(null, null)]
    [InlineData(StatisticsHeroId, null)]
    public async Task Hero_detail_uses_me_alias_only_for_the_resolved_owner(
        string? resolved,
        string? expected
    )
    {
        var queries = QueriesWithHero();
        var controller = CreateController(queries.Object, identities: Lookup(resolved));

        IActionResult result = await controller.GetHero(
            "hero-1",
            "keycloak-subject",
            TestContext.Current.CancellationToken
        );

        Assert.Equal(
            expected,
            Assert.IsType<HeroRankingDetail>(Assert.IsType<OkObjectResult>(result).Value).PlayerId
        );
    }

    [Fact]
    public async Task Opted_in_account_views_add_the_visuals_after_reading_the_ranking()
    {
        var token = TestContext.Current.CancellationToken;
        var queries = QueriesWithHero();
        var entry = new HeroRankingEntry(
            1,
            null,
            "hero-1",
            "Aster",
            "mage",
            7,
            42,
            1,
            0,
            null,
            "me",
            "Ari",
            false
        );
        var otherEntry = entry with
        {
            Rank = 2,
            HeroId = "hero-2",
            HeroName = "Merlin",
            PlayerId = null,
        };
        var page = new HeroRankingPage(
            null,
            "live",
            new RankingStatusDetail(),
            new RankingSeason("all-time", "All time", DateTimeOffset.UnixEpoch, null),
            1,
            50,
            2,
            [entry, otherEntry],
            [entry]
        );
        queries
            .Setup(query =>
                query.GetPageAsync(
                    new HeroRankingRequest(OwnerId, null, "all-time", null, "score", 1, 50),
                    token
                )
            )
            .ReturnsAsync(page);
        var profile = new PlayerProfile(
            "Ari",
            "ari-11111111",
            0,
            0,
            [new ProfileHero("hero-1", "Aster", "mage", 7, 42, 1, 1, 1, 0)],
            [],
            0,
            1,
            20,
            false
        );
        queries
            .Setup(query =>
                query.GetProfileAsync(new ProfileRequest(OwnerId, null, null, 1), token)
            )
            .ReturnsAsync(new ProfileResult(profile));
        var visual = new HeroVisual(new PublicHeroAppearance("male", 8, "bald", null), []);
        var otherVisual = new HeroVisual(
            new PublicHeroAppearance("female", 3, "dap1", 5),
            [new PublicHeroEquipmentItem("WEAPON", "Moonblade", "RARE")]
        );
        var reader = new Mock<IHeroVisualReader>();
        reader
            .Setup(client => client.ReadAsync(It.IsAny<IEnumerable<string>>(), token))
            .ReturnsAsync(
                (IEnumerable<string> ids, CancellationToken _) =>
                    ids.Distinct()
                        .ToDictionary(id => id, id => id == "hero-1" ? visual : otherVisual)
            );
        var controller = new HeroRankingController(
            queries.Object,
            Mock.Of<IPlayerHeroOwnershipClient>(),
            Lookup(OwnerId),
            reader.Object
        );

        var result = await controller.GetHeroes(
            new RankingPaging(),
            token,
            authenticatedPlayer: "keycloak-subject",
            includeVisuals: true
        );
        var ranking = Assert.IsType<HeroRankingPage>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal(
            [entry with { Visual = visual }, otherEntry with { Visual = otherVisual }],
            ranking.Entries
        );
        Assert.Equal(visual, Assert.Single(ranking.Me).Visual);

        result = await controller.GetHero(
            "hero-1",
            "keycloak-subject",
            token,
            includeVisuals: true
        );
        var hero = Assert.IsType<HeroRankingDetail>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal(visual, hero.Visual);

        result = await controller.GetPlayerProfile(
            "me",
            token,
            authenticatedPlayer: "keycloak-subject",
            includeVisuals: true
        );
        var currentProfile = Assert.IsType<PlayerProfile>(
            Assert.IsType<OkObjectResult>(result).Value
        );
        Assert.Equal(visual, Assert.Single(currentProfile.Heroes).Visual);
    }

    [Fact]
    public async Task Hero_detail_unknown_id_answers_not_found()
    {
        var controller = CreateController(Mock.Of<IHeroRankingQueries>());

        IActionResult result = await controller.GetHero(
            "missing",
            "player-1",
            TestContext.Current.CancellationToken
        );

        Assert.IsType<NotFoundResult>(result);
    }

    [Theory]
    [InlineData("me", false)]
    [InlineData("keycloak-subject", true)]
    public async Task Statistics_for_own_hero_return_backend_values(string playerId, bool isDemo)
    {
        var queries = new Mock<IHeroRankingQueries>(MockBehavior.Strict);
        var ownership = new Mock<IPlayerHeroOwnershipClient>(MockBehavior.Strict);
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        ownership
            .Setup(client =>
                client.CheckAsync(
                    "keycloak-subject",
                    Guid.Parse(StatisticsHeroId),
                    cancellationToken
                )
            )
            .ReturnsAsync(new HeroAccess(HeroOwnership.Owned, "mage"));
        var statistics = new HeroStatistics(
            StatisticsHeroId,
            null,
            false,
            isDemo,
            [new("lobbies_joined", 4)]
        );
        queries
            .Setup(query => query.GetStatisticsAsync(StatisticsHeroId, cancellationToken))
            .ReturnsAsync(statistics);
        var controller = CreateController(queries.Object, ownership.Object);

        IActionResult result = await controller.GetHeroStatistics(
            playerId,
            StatisticsHeroId,
            "keycloak-subject",
            cancellationToken
        );

        Assert.Same(statistics, Assert.IsType<OkObjectResult>(result).Value);
        var achievements = new HeroAchievements([], null);
        queries
            .Setup(q => q.GetAchievementsAsync(StatisticsHeroId, "mage", cancellationToken))
            .ReturnsAsync(achievements);
        Assert.Same(
            achievements,
            Assert
                .IsType<OkObjectResult>(
                    await controller.GetHeroAchievements(
                        playerId,
                        StatisticsHeroId,
                        "keycloak-subject",
                        cancellationToken
                    )
                )
                .Value
        );
    }

    [Theory]
    [InlineData(HeroOwnership.Denied, StatusCodes.Status403Forbidden)]
    [InlineData(HeroOwnership.Unavailable, StatusCodes.Status503ServiceUnavailable)]
    public async Task Statistics_require_positive_ownership_before_reading_any_values(
        HeroOwnership result,
        int statusCode
    )
    {
        var ownership = new Mock<IPlayerHeroOwnershipClient>(MockBehavior.Strict);
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        ownership
            .Setup(client =>
                client.CheckAsync(
                    "keycloak-subject",
                    Guid.Parse(StatisticsHeroId),
                    cancellationToken
                )
            )
            .ReturnsAsync(new HeroAccess(result));
        var controller = CreateController(
            Mock.Of<IHeroRankingQueries>(MockBehavior.Strict),
            ownership.Object
        );

        IActionResult response = await controller.GetHeroStatistics(
            "me",
            StatisticsHeroId,
            "keycloak-subject",
            cancellationToken
        );

        var denied = await controller.GetHeroAchievements(
            "me",
            StatisticsHeroId,
            "keycloak-subject",
            cancellationToken
        );
        Assert.Equal(statusCode, Assert.IsType<StatusCodeResult>(denied).StatusCode);
        Assert.Equal(statusCode, Assert.IsType<StatusCodeResult>(response).StatusCode);
    }

    [Theory]
    [InlineData(null, "me", StatisticsHeroId, StatusCodes.Status401Unauthorized)]
    [InlineData(
        "keycloak-subject",
        "another-player",
        StatisticsHeroId,
        StatusCodes.Status403Forbidden
    )]
    [InlineData("keycloak-subject", "me", "not-a-hero-id", StatusCodes.Status403Forbidden)]
    public async Task Statistics_reject_invalid_identity_or_target_before_contacting_player(
        string? identity,
        string playerId,
        string heroId,
        int statusCode
    )
    {
        var controller = CreateController(Mock.Of<IHeroRankingQueries>(MockBehavior.Strict));

        IActionResult result = await controller.GetHeroStatistics(
            playerId,
            heroId,
            identity,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(
            statusCode,
            Assert.IsType<StatusCodeResult>(result, exactMatch: false).StatusCode
        );
    }

    [Fact]
    public async Task Unavailable_player_lookup_does_not_use_the_subject_as_an_owner_id()
    {
        var identity = new Mock<IPlayerIdentityClient>();
        identity
            .Setup(client => client.ResolveAsync(OwnerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PlayerIdentity(false, null));
        var controller = CreateController(QueriesWithHero().Object, identities: identity.Object);
        var result = await controller.GetHeroes(
            new RankingPaging(),
            TestContext.Current.CancellationToken,
            authenticatedPlayer: OwnerId
        );
        Assert.Equal(
            StatusCodes.Status503ServiceUnavailable,
            Assert.IsType<StatusCodeResult>(result).StatusCode
        );
        var detail = await controller.GetHero(
            "hero-1",
            OwnerId,
            TestContext.Current.CancellationToken
        );
        Assert.Equal(
            StatusCodes.Status503ServiceUnavailable,
            Assert.IsType<StatusCodeResult>(detail).StatusCode
        );
    }

    [Fact]
    public async Task Player_profiles_require_authentication_and_validate_history_filters()
    {
        var token = TestContext.Current.CancellationToken;
        var queries = new Mock<IHeroRankingQueries>(MockBehavior.Strict);
        var anonymous = CreateController(queries.Object);
        Assert.IsType<UnauthorizedResult>(await anonymous.GetPlayerProfile(OwnerId, token));
        var controller = CreateController(queries.Object, identities: Lookup(OwnerId));
        Assert.IsType<BadRequestObjectResult>(
            await controller.GetPlayerProfile(
                "me",
                token,
                page: 0,
                authenticatedPlayer: "keycloak-subject"
            )
        );
        Assert.IsType<BadRequestObjectResult>(
            await controller.GetPlayerProfile(
                "me",
                token,
                outcome: "unknown",
                authenticatedPlayer: "keycloak-subject"
            )
        );
        queries
            .Setup(q => q.GetProfileAsync(new ProfileRequest(OwnerId, null, null, 1), token))
            .ReturnsAsync(new ProfileResult(null));
        Assert.IsType<NotFoundResult>(
            await controller.GetPlayerProfile("me", token, authenticatedPlayer: "keycloak-subject")
        );
    }

    [Fact]
    public async Task Public_profile_uses_no_identity_and_never_resolves_me()
    {
        var token = TestContext.Current.CancellationToken;
        var queries = new Mock<IHeroRankingQueries>(MockBehavior.Strict);
        var controller = CreateController(queries.Object);
        const string handle = "ari-11111111";
        Assert.IsType<NotFoundResult>(await controller.GetPublicPlayerProfile("me", token));
        Assert.IsType<BadRequestObjectResult>(
            await controller.GetPublicPlayerProfile(handle, token, page: 0)
        );
        Assert.IsType<BadRequestObjectResult>(
            await controller.GetPublicPlayerProfile(handle, token, outcome: "other")
        );
        var profile = new PlayerProfile("Ari", handle, 1, 0, [], [], 0, 2, 20, false, handle);
        queries
            .Setup(q => q.GetProfileAsync(new ProfileRequest(handle, "h", "victory", 2), token))
            .ReturnsAsync(new ProfileResult(profile));
        var result = await controller.GetPublicPlayerProfile(
            handle,
            token,
            "h",
            "victory",
            page: 2
        );
        Assert.Same(profile, Assert.IsType<OkObjectResult>(result).Value);
        Assert.IsType<BadRequestObjectResult>(
            await controller.GetPublicPlayerProfile(handle, token, party: "duo")
        );
        queries
            .Setup(q =>
                q.GetProfileAsync(new ProfileRequest(handle, null, null, 1, "group"), token)
            )
            .ReturnsAsync(new ProfileResult(profile));
        Assert.Same(
            profile,
            Assert
                .IsType<OkObjectResult>(
                    await controller.GetPublicPlayerProfile(handle, token, party: "group")
                )
                .Value
        );
        queries
            .Setup(q => q.GetProfileAsync(new ProfileRequest(OwnerId, null, null, 1), token))
            .ReturnsAsync(new ProfileResult(null, true));
        Assert.Equal(
            503,
            Assert
                .IsType<StatusCodeResult>(await controller.GetPublicPlayerProfile(OwnerId, token))
                .StatusCode
        );
    }

    private static Mock<IHeroRankingQueries> QueriesWithHero()
    {
        var queries = new Mock<IHeroRankingQueries>(MockBehavior.Strict);
        queries
            .Setup(query => query.GetDetailAsync("hero-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new HeroRankingDetail(
                    "hero-1",
                    "Aldric",
                    "warrior",
                    9,
                    0,
                    DateTimeOffset.UtcNow,
                    0,
                    100,
                    [],
                    0,
                    0,
                    OwnerId
                )
            );
        return queries;
    }

    [Fact]
    public async Task Account_reads_resolve_the_authenticated_player_and_do_not_accept_a_requested_owner()
    {
        var ct = TestContext.Current.CancellationToken;
        var queries = new Mock<IHeroRankingQueries>(MockBehavior.Strict);
        queries
            .Setup(q => q.GetWalletStatisticsAsync(Guid.Parse(OwnerId), ct))
            .ReturnsAsync(Array.Empty<WalletStatistics>());
        var controller = CreateController(queries.Object, identities: Lookup(OwnerId));
        controller.Request.Headers["X-User-Id"] = "keycloak-subject";
        queries
            .Setup(q => q.GetPlayerAchievementsAsync(Guid.Parse(OwnerId), ct))
            .ReturnsAsync(new HeroAchievements([], null));
        Assert.IsType<OkObjectResult>(await controller.GetPlayerAchievements(ct));
        Assert.IsType<OkObjectResult>(await controller.GetWalletStatistics(ct));
        queries.VerifyAll();
        var method = typeof(HeroRankingController).GetMethod(
            nameof(HeroRankingController.GetWalletStatistics)
        )!;
        var cache = Assert.Single(
            method.GetCustomAttributes(typeof(ResponseCacheAttribute), false)
        );
        Assert.True(((ResponseCacheAttribute)cache).NoStore);
    }

    [Theory]
    [InlineData(true, 403)]
    [InlineData(false, 503)]
    public async Task Account_reads_fail_closed_when_identity_is_unknown(bool available, int status)
    {
        var ct = TestContext.Current.CancellationToken;
        var queries = new Mock<IHeroRankingQueries>(MockBehavior.Strict);
        var client = new Mock<IPlayerIdentityClient>(MockBehavior.Strict);
        client
            .Setup(i => i.ResolveAsync("subject", ct))
            .ReturnsAsync(new PlayerIdentity(available, null));
        var controller = CreateController(queries.Object, identities: client.Object);
        controller.Request.Headers["X-User-Id"] = "subject";
        Assert.Equal(
            status,
            Assert.IsType<StatusCodeResult>(await controller.GetWalletStatistics(ct)).StatusCode
        );
        Assert.Equal(
            status,
            Assert.IsType<StatusCodeResult>(await controller.GetPlayerAchievements(ct)).StatusCode
        );
        controller.Request.Headers.Clear();
        Assert.IsType<UnauthorizedResult>(await controller.GetWalletStatistics(ct));
        Assert.IsType<UnauthorizedResult>(await controller.GetPlayerAchievements(ct));
        controller.Request.Headers["X-User-Id"] = new Microsoft.Extensions.Primitives.StringValues(
            new[] { "first", "second" }
        );
        Assert.IsType<UnauthorizedResult>(await controller.GetWalletStatistics(ct));
        Assert.IsType<UnauthorizedResult>(await controller.GetPlayerAchievements(ct));
    }

    [Fact]
    public async Task Explorer_authenticates_the_hero_and_resolves_the_account_independently()
    {
        var token = TestContext.Current.CancellationToken;
        var hero = Guid.Parse(StatisticsHeroId);
        var ownership = new Mock<IPlayerHeroOwnershipClient>(MockBehavior.Strict);
        ownership
            .Setup(o => o.CheckAsync("keycloak-subject", hero, token))
            .ReturnsAsync(new HeroAccess(HeroOwnership.Owned, "mage"));
        var queries = new Mock<IHeroRankingQueries>(MockBehavior.Strict);
        var request = new StatisticsRequest(Guid.Parse(OwnerId), hero, 15);
        var result = new StatisticsExplorer(hero, null, 15, []);
        queries.Setup(q => q.GetExplorerAsync(request, token)).ReturnsAsync(result);
        var controller = CreateController(queries.Object, ownership.Object, Lookup(OwnerId));
        controller.Request.Headers["X-User-Id"] = "keycloak-subject";
        Assert.Same(
            result,
            Assert.IsType<OkObjectResult>(await controller.GetExplorer(hero, token, 15, "fr")).Value
        );
        ownership.VerifyAll();
        queries.VerifyAll();
        var method = typeof(HeroRankingController).GetMethod(
            nameof(HeroRankingController.GetExplorer)
        )!;
        var cache = Assert.Single(
            method.GetCustomAttributes(typeof(ResponseCacheAttribute), false)
        );
        Assert.True(((ResponseCacheAttribute)cache).NoStore);
    }

    [Fact]
    public async Task Explorer_rejects_bad_requests_before_contacting_Player()
    {
        var token = TestContext.Current.CancellationToken;
        var hero = Guid.Parse(StatisticsHeroId);
        var controller = CreateController(Mock.Of<IHeroRankingQueries>(MockBehavior.Strict));
        Assert.IsType<UnauthorizedResult>(await controller.GetExplorer(hero, token));
        controller.Request.Headers["X-User-Id"] = new Microsoft.Extensions.Primitives.StringValues(
            new[] { "one", "two" }
        );
        Assert.IsType<UnauthorizedResult>(await controller.GetExplorer(hero, token));
        controller.Request.Headers["X-User-Id"] = " ";
        Assert.IsType<UnauthorizedResult>(await controller.GetExplorer(hero, token));
        controller.Request.Headers["X-User-Id"] = "subject";
        Assert.IsType<BadRequestResult>(await controller.GetExplorer(Guid.Empty, token));
        Assert.IsType<BadRequestResult>(await controller.GetExplorer(hero, token, 0));
        Assert.IsType<BadRequestResult>(await controller.GetExplorer(hero, token, 18));
        Assert.IsType<BadRequestResult>(await controller.GetExplorer(hero, token, 1, "es"));
    }

    [Theory]
    [InlineData(HeroOwnership.Denied, true, 403)]
    [InlineData(HeroOwnership.Unavailable, true, 503)]
    [InlineData(HeroOwnership.Owned, true, 403)]
    [InlineData(HeroOwnership.Owned, false, 503)]
    public async Task Explorer_never_falls_back_to_public_data(
        HeroOwnership access,
        bool available,
        int expected
    )
    {
        var token = TestContext.Current.CancellationToken;
        var hero = Guid.Parse(StatisticsHeroId);
        var ownership = new Mock<IPlayerHeroOwnershipClient>(MockBehavior.Strict);
        ownership
            .Setup(o => o.CheckAsync("subject", hero, token))
            .ReturnsAsync(new HeroAccess(access));
        var identities = new Mock<IPlayerIdentityClient>(MockBehavior.Strict);
        if (access == HeroOwnership.Owned)
            identities
                .Setup(i => i.ResolveAsync("subject", token))
                .ReturnsAsync(new PlayerIdentity(available, null));
        var controller = CreateController(
            Mock.Of<IHeroRankingQueries>(MockBehavior.Strict),
            ownership.Object,
            identities.Object
        );
        controller.Request.Headers["X-User-Id"] = "subject";
        Assert.Equal(
            expected,
            Assert.IsType<StatusCodeResult>(await controller.GetExplorer(hero, token)).StatusCode
        );
        ownership.VerifyAll();
        identities.VerifyAll();
    }

    private static IPlayerIdentityClient Lookup(string? owner)
    {
        var client = new Mock<IPlayerIdentityClient>(MockBehavior.Strict);
        client
            .Setup(identity =>
                identity.ResolveAsync("keycloak-subject", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(new PlayerIdentity(true, owner is null ? null : Guid.Parse(owner)));
        return client.Object;
    }

    private static HeroRankingController CreateController(
        IHeroRankingQueries queries,
        IPlayerHeroOwnershipClient? ownership = null,
        IPlayerIdentityClient? identities = null
    )
    {
        return new HeroRankingController(
            queries,
            ownership ?? Mock.Of<IPlayerHeroOwnershipClient>(MockBehavior.Strict),
            identities ?? Mock.Of<IPlayerIdentityClient>(MockBehavior.Strict)
        )
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
    }
}
