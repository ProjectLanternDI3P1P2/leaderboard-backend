using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Application.Features.WarehouseRebuildUseCase;
using Leaderboard.Domain.Entities;
using Leaderboard.Infrastructure.Persistence;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Infrastructure.Persistence.Warehouse;
using Leaderboard.Infrastructure.Warehouse;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Leaderboard.Test.Warehouse;
using Microsoft.EntityFrameworkCore;
using HeroRankingEntity = Leaderboard.Domain.Entities.HeroRanking;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class ConsolidatedHeroRankingTests : IAsyncLifetime
{
    private WarehouseTestHarness harness = null!;

    public async ValueTask InitializeAsync() =>
        harness = await WarehouseTestHarness.CreateAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync() => await harness.DisposeAsync();

    [Fact]
    public async Task Completed_generation_serves_fifty_real_heroes_per_page_with_stable_ties()
    {
        var events = new List<RawEvent>();
        for (int index = 1; index <= 60; index++)
        {
            string heroId = HeroId(index);
            DateTimeOffset receivedAt = RawEventBuilder.Origin.AddSeconds(index * 2);
            events.Add(RawEventBuilder.HeroCreated(RawEventBuilder.Ari, heroId, receivedAt));
            events.Add(
                RawEventBuilder.XpAwarded(
                    RawEventBuilder.Ari,
                    heroId,
                    1000,
                    receivedAt.AddSeconds(1)
                )
            );
        }
        events.Add(RawEventBuilder.Redelivery(events[1], RawEventBuilder.Origin.AddMinutes(10)));
        await harness.RawEventStore.AppendAsync(events, TestContext.Current.CancellationToken);

        WarehouseRebuildReport rebuild = await harness.StartAsync(
            TestContext.Current.CancellationToken
        );
        await harness.RunAsync(7, TestContext.Current.CancellationToken);

        await using LeaderboardDbContext database = harness.CreateDbContext();
        var queries = new HeroRankingQueries(database);
        var first = await queries.GetPublicAsync(
            null,
            "all-time",
            null,
            "total-xp",
            1,
            50,
            TestContext.Current.CancellationToken
        );
        var second = await queries.GetPublicAsync(
            null,
            "all-time",
            null,
            "total-xp",
            2,
            50,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(60, first.TotalCount);
        Assert.Equal(50, first.Entries.Count);
        Assert.Equal(10, second.Entries.Count);
        Assert.Equal(
            Enumerable.Range(1, 60).Select(HeroId),
            first.Entries.Concat(second.Entries).Select(hero => hero.HeroId)
        );
        Assert.Equal(
            Enumerable.Range(1, 60),
            first.Entries.Concat(second.Entries).Select(hero => hero.Rank)
        );
        Assert.Equal(
            rebuild.Id,
            (
                await database
                    .WarehouseRebuilds.AsNoTracking()
                    .SingleAsync(TestContext.Current.CancellationToken)
            ).Id
        );
        Assert.NotNull(first.ConsolidatedAt);
    }

    [Theory]
    [InlineData("week")]
    [InlineData("season")]
    public async Task Limited_periods_never_reuse_the_lifetime_score(string period)
    {
        var token = TestContext.Current.CancellationToken;
        await harness.RawEventStore.AppendAsync(
            [
                RawEventBuilder.XpAwarded(
                    RawEventBuilder.Ari,
                    HeroId(1),
                    450,
                    RawEventBuilder.Origin
                ),
            ],
            token
        );
        // Publish in the next calendar quarter, independent of the test runner clock.
        await using var db = harness.CreateDbContext();
        db.WarehouseRebuilds.Add(WarehouseRebuild.Request(RawEventBuilder.Origin.AddMonths(3)));
        await db.SaveChangesAsync(token);
        await harness.RunAsync(1, token);
        db.ChangeTracker.Clear();
        db.HeroRankings.Add(
            new HeroRankingEntity
            {
                HeroId = "demo",
                PlayerId = "visitor",
                WeekXp = 20,
                SeasonXp = 100,
                AllTimeXp = 500,
            }
        );
        await db.SaveChangesAsync(token);
        var queries = new HeroRankingQueries(db);
        var cumulative = await queries.GetPublicAsync(
            null,
            "all-time",
            null,
            "score",
            1,
            50,
            token
        );
        Assert.Equal(450, Assert.Single(cumulative.Entries).Score);
        var restricted = await queries.GetPublicAsync(null, period, null, "score", 1, 50, token);
        var personal = await queries.GetPageAsync(
            new HeroRankingRequest(RawEventBuilder.Ari, null, period, null, "score", 1, 50),
            token
        );
        Assert.Equal(cumulative.ConsolidatedAt, restricted.ConsolidatedAt);
        Assert.Equal(cumulative.Catalogue, personal.Catalogue);
        Assert.Empty(restricted.Entries);
        Assert.Empty(personal.Entries);
        Assert.Empty(personal.Me);
    }

    [Fact]
    public async Task Interrupted_rebuild_keeps_the_last_complete_hero_score_visible()
    {
        string heroId = HeroId(1);
        await harness.RawEventStore.AppendAsync(
            [
                RawEventBuilder.HeroCreated(RawEventBuilder.Ari, heroId, RawEventBuilder.Origin),
                RawEventBuilder.XpAwarded(
                    RawEventBuilder.Ari,
                    heroId,
                    1000,
                    RawEventBuilder.Origin.AddSeconds(1)
                ),
            ],
            TestContext.Current.CancellationToken
        );
        await harness.StartAsync(TestContext.Current.CancellationToken);
        await harness.RunAsync(1, TestContext.Current.CancellationToken);
        Assert.Equal(1000, (await ReadPublicAsync()).Entries.Single().TotalXp);

        await harness.RawEventStore.AppendAsync(
            [
                RawEventBuilder.XpAwarded(
                    RawEventBuilder.Ari,
                    heroId,
                    2000,
                    DateTimeOffset.UtcNow.AddSeconds(-1)
                ),
            ],
            TestContext.Current.CancellationToken
        );
        WarehouseRebuildReport second = await harness.StartAsync(
            TestContext.Current.CancellationToken
        );
        using CancellationTokenSource stop = new();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            harness.RunAsync(
                1,
                stop.Token,
                new InterruptingRawEventStore(harness.RawEventStore, 2, stop)
            )
        );
        Assert.Equal(1000, (await ReadPublicAsync()).Entries.Single().TotalXp);

        await harness.ResumeAsync(second.Id, TestContext.Current.CancellationToken);
        await harness.RunAsync(1, TestContext.Current.CancellationToken);
        Assert.Equal(2000, (await ReadPublicAsync()).Entries.Single().TotalXp);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Legacy_generation_rebuilds_lobby_and_dungeon_counts_by_hero_without_new_receipts(
        bool includedLobbies
    )
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        DateTimeOffset firstReceipt = RawEventBuilder.Origin;
        RawEvent firstJoin = ParticipantJoined(HeroId(1), firstReceipt);
        var start = EventFixtures.Load("run-started.json");
        start.DungeonRunStarted.Participants[0].HeroId = HeroId(1);
        start.DungeonRunStarted.Participants[1].HeroId = HeroId(2);
        start.DungeonRunStarted.Participants[1].PlayerId = start
            .DungeonRunStarted
            .Participants[0]
            .PlayerId;
        RawEvent firstStart = RawEventBuilder.FromEnvelope(start, firstReceipt.AddSeconds(4));
        start.MessageId = Guid.NewGuid().ToString();
        start.DungeonRunStarted.DungeonId = Guid.NewGuid().ToString();
        start.DungeonRunStarted.Participants.RemoveAt(1);
        RawEvent secondStart = RawEventBuilder.FromEnvelope(start, firstReceipt.AddSeconds(5));

        await harness.RawEventStore.AppendAsync(
            [
                firstJoin,
                ParticipantJoined(HeroId(1), firstReceipt.AddSeconds(1)),
                ParticipantJoined(HeroId(2), firstReceipt.AddSeconds(2)),
                RawEventBuilder.Redelivery(firstJoin, firstReceipt.AddSeconds(3)),
                firstStart,
                secondStart,
                RawEventBuilder.Redelivery(firstStart, firstReceipt.AddSeconds(6)),
            ],
            cancellationToken
        );

        WarehouseRebuild legacy = WarehouseRebuild.Request(firstReceipt.AddDays(1));
        legacy.Start(legacy.RequestedAt);
        legacy.Complete(legacy.RequestedAt);
        await using LeaderboardDbContext database = harness.CreateDbContext();
        database.WarehouseRebuilds.Add(legacy);
        if (includedLobbies)
        {
            database.HeroLobbyStatistics.Add(
                new HeroLobbyStatistic
                {
                    GenerationId = legacy.GenerationId,
                    HeroId = HeroId(1),
                    LobbiesJoined = 2,
                }
            );
        }
        await database.SaveChangesAsync(cancellationToken);
        await new PostgresWarehouseStore(database).ActivateAsync(legacy, cancellationToken);
        await database
            .WarehouseRebuilds.Where(rebuild => rebuild.Id == legacy.Id)
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(
                            rebuild => rebuild.IncludesHeroLobbyStatistics,
                            includedLobbies
                        )
                        .SetProperty(rebuild => rebuild.HeroStatisticsVersion, (int?)null),
                cancellationToken
            );
        var queries = new HeroRankingQueries(database);
        var before = (await queries.GetStatisticsAsync(HeroId(1), cancellationToken)).Statistics;
        if (includedLobbies)
        {
            var lobby = Assert.Single(before);
            Assert.Equal("lobbies_joined", lobby.Key);
            Assert.Equal(2, lobby.Value);
        }
        else
        {
            Assert.Empty(before);
        }
        var scheduler = new WarehouseRebuildScheduler(database, harness.RawEventStore);
        DateTimeOffset now = legacy.ConsolidatedUntil.AddDays(1);
        Assert.False(
            await harness.RawEventStore.HasValidEventsAsync(
                legacy.ConsolidatedUntil,
                now,
                cancellationToken
            )
        );
        await scheduler.ScheduleIfNeededAsync(now, TimeSpan.FromMinutes(1), cancellationToken);
        await harness.RunAsync(1, cancellationToken);

        long[] expectedCounts = [2, 1, 0];
        for (int index = 0; index < expectedCounts.Length; index++)
        {
            var statistics = await queries.GetStatisticsAsync(HeroId(index + 1), cancellationToken);
            Assert.Equal(
                expectedCounts[index],
                Assert
                    .Single(statistics.Statistics, statistic => statistic.Key == "lobbies_joined")
                    .Value
            );
            Assert.Equal(
                expectedCounts[index],
                Assert
                    .Single(statistics.Statistics, statistic => statistic.Key == "dungeons_started")
                    .Value
            );
            Assert.False(statistics.IsDemo);
            Assert.NotNull(statistics.ConsolidatedAt);
        }

        Assert.Empty((await ReadPublicAsync()).Entries);
        await scheduler.ScheduleIfNeededAsync(
            now.AddMinutes(1),
            TimeSpan.FromMinutes(1),
            cancellationToken
        );
        Assert.Equal(2, await database.WarehouseRebuilds.CountAsync(cancellationToken));
    }

    private static RawEvent ParticipantJoined(string heroId, DateTimeOffset receivedAt)
    {
        var envelope = EventFixtures.Load("participant-creator.json");
        envelope.MessageId = Guid.NewGuid().ToString("D");
        envelope.ParticipantJoined.Actor.PlayerId = RawEventBuilder.Ari;
        envelope.ParticipantJoined.Actor.HeroId = heroId;
        return RawEventBuilder.FromEnvelope(envelope, receivedAt);
    }

    [Fact]
    public async Task Empty_completed_generation_does_not_show_development_seed_rows()
    {
        await using (LeaderboardDbContext database = harness.CreateDbContext())
        {
            database.HeroRankings.Add(
                new HeroRankingEntity
                {
                    HeroId = HeroId(1),
                    HeroName = "Demo hero",
                    HeroClass = "warrior",
                    PlayerId = RawEventBuilder.Ari,
                    AllTimeXp = 1000,
                    CreatedAt = RawEventBuilder.Origin,
                    SeededAt = RawEventBuilder.Origin,
                }
            );
            await database.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await harness.StartAsync(TestContext.Current.CancellationToken);
        await harness.RunAsync(7, TestContext.Current.CancellationToken);

        var ranking = await ReadPublicAsync();
        Assert.Empty(ranking.Entries);
        Assert.Equal(0, ranking.TotalCount);
        Assert.NotNull(ranking.ConsolidatedAt);
    }

    private async Task<Leaderboard.Application.Features.HeroRanking.PublicHeroRanking> ReadPublicAsync()
    {
        await using LeaderboardDbContext database = harness.CreateDbContext();
        return await new HeroRankingQueries(database).GetPublicAsync(
            null,
            "all-time",
            null,
            "total-xp",
            1,
            50,
            TestContext.Current.CancellationToken
        );
    }

    private static string HeroId(int index) => $"00000000-0000-0000-0000-{index:000000000000}";
}
