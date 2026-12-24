using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Persistence;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Infrastructure.Warehouse;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Leaderboard.Test.Warehouse;
using Microsoft.EntityFrameworkCore;
using HeroRankingEntity = Leaderboard.Domain.Entities.HeroRanking;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class HeroDeletionTests
{
    private const string Ranked = "00000000-0000-4000-8000-000000000001";
    private const string Unranked = "00000000-0000-4000-8000-000000000002";
    private const string Surviving = "00000000-0000-4000-8000-000000000003";

    [Fact]
    public async Task Deletion_unlinks_all_generations_but_preserves_matches_and_raw_history_on_replay()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        using var profiles = new SeededHeroProfiles(Ranked, Unranked, Surviving);
        using var http = new HttpClient(profiles) { BaseAddress = new Uri("http://player") };
        var player = new PlayerHeroProfilesClient(http);
        RawEvent[] history = HeroHistory();
        await harness.RawEventStore.AppendAsync(history, token);
        await using LeaderboardDbContext db = harness.CreateDbContext();
        db.HeroRankings.Add(
            new HeroRankingEntity
            {
                HeroId = Ranked,
                HeroName = "Fenn",
                HeroClass = "mage",
                PlayerId = RawEventBuilder.Ari,
                PlayerName = "Ari",
                CreatedAt = RawEventBuilder.Origin,
                SeededAt = RawEventBuilder.Origin,
            }
        );
        await db.SaveChangesAsync(token);
        var queries = new HeroRankingQueries(db);
        await ConsolidateAsync(harness, player, token);
        Assert.NotNull(await queries.GetDetailAsync(Unranked, token));
        await AssertMatchCountAsync(db, token);

        profiles.Delete(Ranked);
        profiles.Delete(Unranked);
        await AssertRankingsAsync(queries, [Ranked, Surviving], token);

        // A second full replay must not recreate links or count the match twice.
        for (int cycle = 0; cycle < 2; cycle++)
        {
            await ConsolidateAsync(harness, player, token);
            await AssertRankingsAsync(queries, [Surviving], token);
            Assert.Null(await queries.GetDetailAsync(Ranked, token));
            Assert.Null(await queries.GetDetailAsync(Unranked, token));
            Assert.False(
                await db.HeroRankingSnapshots.AnyAsync(
                    hero => hero.HeroId == Ranked || hero.HeroId == Unranked,
                    token
                )
            );
            Assert.False(
                await db.HeroRankings.AnyAsync(
                    hero =>
                        hero.HeroId == Ranked && (hero.PlayerId != null || hero.PlayerName != null),
                    token
                )
            );
            await AssertMatchCountAsync(db, token);
            var receipts = await harness
                .RawEventStore.GetByPeriodAsync(
                    DateTimeOffset.UnixEpoch,
                    DateTimeOffset.UtcNow,
                    token
                )
                .ToListAsync(token);
            receipts
                .Should()
                .BeEquivalentTo(history, options =>
                    options.ComparingByMembers<RawEvent>().WithStrictOrdering()
                );
        }
    }

    [Fact]
    public async Task Unavailable_player_keeps_the_last_ranking_until_a_successful_consolidation()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        using var profiles = new SeededHeroProfiles(Ranked);
        using var http = new HttpClient(profiles) { BaseAddress = new Uri("http://player") };
        var player = new PlayerHeroProfilesClient(http);
        await harness.RawEventStore.AppendAsync(
            [RawEventBuilder.XpAwarded(RawEventBuilder.Ari, Ranked, 1000, RawEventBuilder.Origin)],
            token
        );
        await ConsolidateAsync(harness, player, token);
        profiles.Delete(Ranked);
        profiles.Unavailable = true;
        var pending = await harness.StartAsync(token);
        await harness.RunAsync(1, token, heroProfiles: player);
        Assert.Equal(
            WarehouseRebuildStatus.Failed,
            (await harness.GetRebuildAsync(pending.Id)).Status
        );
        await using var db = harness.CreateDbContext();
        var queries = new HeroRankingQueries(db);
        await AssertRankingsAsync(queries, [Ranked], token);

        profiles.Unavailable = false;
        await ConsolidateAsync(harness, player, token);
        await AssertRankingsAsync(queries, [], token);
        // Even the failed generation retained for resumption must be unlinked.
        Assert.False(await db.HeroRankingSnapshots.AnyAsync(token));
    }

    [Fact]
    public async Task Idle_scheduler_detects_a_deletion_without_new_receipts_and_stops_after_unlinking()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        using var profiles = new SeededHeroProfiles(Unranked);
        using var http = new HttpClient(profiles) { BaseAddress = new Uri("http://player") };
        var player = new PlayerHeroProfilesClient(http);
        await harness.RawEventStore.AppendAsync(
            [RawEventBuilder.HeroCreated(RawEventBuilder.Ari, Unranked, RawEventBuilder.Origin)],
            token
        );
        await ConsolidateAsync(harness, player, token);

        await using var db = harness.CreateDbContext();
        var scheduler = new WarehouseRebuildScheduler(db, harness.RawEventStore, player);
        TimeSpan interval = TimeSpan.FromMinutes(1);
        DateTimeOffset tick = DateTimeOffset.UtcNow + interval;
        await scheduler.ScheduleIfNeededAsync(tick, interval, token);
        Assert.Equal(1, await db.WarehouseRebuilds.CountAsync(token));

        // Rows published before the public_handle migration are refreshed without a new event.
        await db.HeroRankingSnapshots.ExecuteUpdateAsync(
            update => update.SetProperty(h => h.PublicHandle, (string?)null),
            token
        );
        await scheduler.ScheduleIfNeededAsync(tick + interval, interval, token);
        await harness.RunAsync(1, token, heroProfiles: player);
        Assert.True(
            await db.HeroRankingSnapshots.AnyAsync(h => h.PublicHandle == "ari-11111111", token)
        );
        tick += interval;
        profiles.Delete(Unranked);
        await scheduler.ScheduleIfNeededAsync(tick + interval, interval, token);
        Assert.True(
            await db.WarehouseRebuilds.AnyAsync(
                r => r.Status == WarehouseRebuildStatus.Pending,
                token
            )
        );
        await harness.RunAsync(1, token, heroProfiles: player);
        Assert.False(await db.HeroRankingSnapshots.AnyAsync(token));
        await scheduler.ScheduleIfNeededAsync(tick + interval + interval, interval, token);
        Assert.Equal(3, await db.WarehouseRebuilds.CountAsync(token));
    }

    [Fact]
    public async Task Replay_cannot_recreate_an_excluded_link_unless_Player_returns_the_profile()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        using var profiles = new SeededHeroProfiles();
        using var http = new HttpClient(profiles) { BaseAddress = new Uri("http://player") };
        var player = new PlayerHeroProfilesClient(http);
        await harness.RawEventStore.AppendAsync(
            [RawEventBuilder.XpAwarded(RawEventBuilder.Ari, Ranked, 1000, RawEventBuilder.Origin)],
            token
        );
        await ConsolidateAsync(harness, player, token);
        await using var db = harness.CreateDbContext();
        Assert.Equal(Ranked, (await db.ExcludedHeroes.SingleAsync(token)).HeroId);

        await harness.StartAsync(token);
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            harness.RunAsync(
                1,
                stop.Token,
                new InterruptingRawEventStore(harness.RawEventStore, 1, stop),
                player
            )
        );
        Assert.False(await db.HeroRankingSnapshots.AnyAsync(token));

        // Player may initially have no record of an ID. Only a positive reply lifts the exclusion.
        profiles.Add(Ranked);
        await ConsolidateAsync(harness, player, token);
        Assert.False(await db.ExcludedHeroes.AnyAsync(token));
        await AssertRankingsAsync(new HeroRankingQueries(db), [Ranked], token);
    }

    private static RawEvent[] HeroHistory()
    {
        var match = EventFixtures.Load("run-ended-won.json");
        match.DungeonRunEnded.Participants.RemoveAt(1);
        match.DungeonRunEnded.Participants[0].PlayerId = RawEventBuilder.Ari;
        match.DungeonRunEnded.Participants[0].HeroId = Ranked;
        DateTimeOffset origin = RawEventBuilder.Origin;
        return
        [
            RawEventBuilder.HeroCreated(RawEventBuilder.Ari, Ranked, origin),
            RawEventBuilder.HeroCreated(RawEventBuilder.Ari, Unranked, origin.AddSeconds(1)),
            RawEventBuilder.HeroCreated(RawEventBuilder.Ari, Surviving, origin.AddSeconds(2)),
            RawEventBuilder.FromEnvelope(match, origin.AddSeconds(3)),
            RawEventBuilder.XpAwarded(RawEventBuilder.Ari, Ranked, 1000, origin.AddSeconds(4)),
            RawEventBuilder.XpAwarded(RawEventBuilder.Ari, Surviving, 500, origin.AddSeconds(5)),
        ];
    }

    private static async Task ConsolidateAsync(
        WarehouseTestHarness harness,
        PlayerHeroProfilesClient player,
        CancellationToken token
    )
    {
        var pending = await harness.StartAsync(token);
        await harness.RunAsync(2, token, heroProfiles: player);
        var rebuild = await harness.GetRebuildAsync(pending.Id);
        Assert.Equal(WarehouseRebuildStatus.Completed, rebuild.Status);
    }

    private static async Task AssertRankingsAsync(
        HeroRankingQueries queries,
        string[] expected,
        CancellationToken token
    )
    {
        var ranking = await queries.GetPublicAsync(
            null,
            "all-time",
            null,
            "total-xp",
            1,
            50,
            token
        );
        var personal = await queries.GetPageAsync(
            new HeroRankingRequest(RawEventBuilder.Ari, null, "all-time", null, "total-xp", 1, 50),
            token
        );
        Assert.All(ranking.Entries, row =>
        {
            Assert.Null(row.PlayerId);
            Assert.Equal("ari-11111111", row.ProfileRef);
        });
        Assert.Equal(expected, ranking.Entries.Select(hero => hero.HeroId));
        Assert.Equal(expected, personal.Entries.Select(hero => hero.HeroId));
        Assert.Equal(expected, personal.Me.Select(hero => hero.HeroId));
        Assert.All(personal.Me, hero => Assert.Equal("Ari", hero.PlayerName));
    }

    private static async Task AssertMatchCountAsync(
        LeaderboardDbContext db,
        CancellationToken token
    )
    {
        long matches = await (
            from action in db.PlayerActionStatistics
            join state in db.WarehouseState on action.GenerationId equals state.ActiveGenerationId
            where action.ActionType == "dungeon.dungeon-run-ended"
            select action.ActionCount
        ).SumAsync(token);
        Assert.Equal(1, matches);
    }
}

internal sealed class SeededHeroProfiles(params string[] heroIds) : HttpMessageHandler
{
    private readonly HashSet<Guid> active = [.. heroIds.Select(Guid.Parse)];

    public bool Unavailable { get; set; }
    public string HeroName { get; set; } = "Fenn";

    public void Add(string heroId) => active.Add(Guid.Parse(heroId));

    public void Delete(string heroId) => active.Remove(Guid.Parse(heroId));

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        if (Unavailable)
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

        var requested = await request.Content!.ReadFromJsonAsync<Guid[]>(cancellationToken);
        var profiles = requested!
            .Where(active.Contains)
            .Select(id => new PlayerHeroProfile(id, HeroName, "mage", "Ari", "ari-11111111"));
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(profiles),
        };
    }
}
