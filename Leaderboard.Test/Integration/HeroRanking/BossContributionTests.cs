using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Domain.ValueObjects;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Infrastructure.Persistence.Warehouse;
using Leaderboard.Infrastructure.Warehouse;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class BossContributionTests
{
    private static readonly DateTimeOffset Cutoff = Origin.AddDays(1);

    [Fact]
    public async Task Each_hero_receives_defeated_boss_points_once_across_generations()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var win = EventFixtures.Load("combat-completed-won.json");
        var result = win.CombatCompleted.Result;
        var heroes = result.Participants;
        heroes[1].PlayerId = heroes[0].PlayerId;
        // The fixture already contains one defeated normal enemy and one boss.
        for (int i = 0; i < 2; i++)
        {
            var mini = result.MonsterResults[0].Clone();
            mini.Monster.Rank = MonsterRank.MiniBoss;
            mini.Monster.MonsterInstanceId = Guid.NewGuid().ToString();
            result.MonsterResults.Add(mini);
        }
        var ended = EventFixtures.Load("combat-ended-won.json");
        ended.CombatEnded = result.Clone();
        var dungeon = EventFixtures.Load("run-ended-won.json");
        dungeon.DungeonRunEnded.Participants[1].PlayerId = heroes[0].PlayerId;
        var accepted = FromEnvelope(win, Origin);
        await harness.RawEventStore.AppendAsync(
            [
                .. heroes.Select(hero => XpAwarded(hero.PlayerId, hero.HeroId, 100, Origin)),
                FromEnvelope(ended, Origin),
                accepted,
                Redelivery(accepted, Origin.AddSeconds(1)),
                FromEnvelope(dungeon, Origin.AddSeconds(2)),
            ],
            token
        );

        await using var db = harness.CreateDbContext();
        var baseline = WarehouseRebuild.Request(Cutoff);
        db.WarehouseRebuilds.Add(baseline);
        await db.SaveChangesAsync(token);
        await harness.RunAsync(1, token);
        await CheckScoresAsync(harness, baseline.GenerationId, 2, token);

        // A mini-boss was defeated in a lost combat. Its surviving boss is worth zero.
        var loss = EventFixtures.Load("combat-completed-lost.json");
        loss.CombatCompleted.Result.Participants[1].PlayerId = heroes[0].PlayerId;
        loss.CombatCompleted.Result.MonsterResults[0].Monster.Rank = MonsterRank.MiniBoss;
        await harness.RawEventStore.AppendAsync(
            [Redelivery(accepted, Cutoff.AddSeconds(1)), FromEnvelope(loss, Cutoff.AddSeconds(2))],
            token
        );
        await new WarehouseRebuildScheduler(db, harness.RawEventStore).ScheduleIfNeededAsync(
            Cutoff.AddMinutes(2),
            TimeSpan.FromMinutes(1),
            token
        );
        var increment = await db
            .WarehouseRebuilds.AsNoTracking()
            .SingleAsync(rebuild => rebuild.Status == WarehouseRebuildStatus.Pending, token);
        Assert.Equal(baseline.GenerationId, increment.BaseGenerationId);
        await harness.RunAsync(10, token);
        await CheckScoresAsync(harness, increment.GenerationId, 3, token);
        var detail = await new HeroRankingQueries(db).GetDetailAsync(heroes[0].HeroId, token);
        Assert.NotNull(detail);
        Assert.Equal(1, detail.BossesDefeated);
        var published = await harness.GetRebuildAsync(increment.Id);
        Assert.Equal(1, published.DuplicatesIgnored);
        Assert.Equal(1, published.EventsApplied);
        var generation = await harness.GetGenerationAsync(increment.GenerationId);
        var combats = Assert.Single(generation.Actions, row => row.ActionType == win.EventType);
        Assert.Equal(2, combats.ActionCount);
    }

    [Fact]
    public async Task Resumed_legacy_projection_keeps_xp_only_until_monsters_have_been_backfilled()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await using var db = harness.CreateDbContext();
        var legacy = WarehouseRebuild.Request(Cutoff);
        legacy.Start(Cutoff);
        legacy.Complete(Cutoff);
        db.WarehouseRebuilds.Add(legacy);
        db.Entry(legacy).Property(r => r.HeroStatisticsVersion).CurrentValue = 4;
        string hero = Guid.NewGuid().ToString();
        db.HeroRankingSnapshots.Add(
            new HeroRankingSnapshot
            {
                GenerationId = legacy.GenerationId,
                HeroId = hero,
                PlayerId = Ari,
                TotalXp = 100,
                FirstSeenAt = Origin,
                LastActivityAt = Origin,
            }
        );
        db.HeroDungeonStatistics.Add(
            new HeroDungeonStatistic
            {
                GenerationId = legacy.GenerationId,
                HeroId = hero,
                GamesCompleted = 1,
                DungeonsCompleted = 1,
            }
        );
        await db.SaveChangesAsync(token);
        await new PostgresWarehouseStore(db).ActivateAsync(legacy, token);
        var publicPage = await new HeroRankingQueries(db).GetPublicAsync(
            null,
            "all-time",
            null,
            "score",
            1,
            50,
            token
        );
        Assert.Equal(100, Assert.Single(publicPage.Entries).Score);
        Assert.Equal("total-xp", Assert.Single(publicPage.Catalogue, stat => stat.Counted).Key);
        await new WarehouseRebuildScheduler(db, harness.RawEventStore).ScheduleIfNeededAsync(
            Cutoff.AddMinutes(2),
            TimeSpan.FromMinutes(1),
            token
        );
        var next = await db.WarehouseRebuilds.SingleAsync(
            r => r.Status == WarehouseRebuildStatus.Pending,
            token
        );
        Assert.Null(next.BaseGenerationId);
    }

    private static async Task CheckScoresAsync(
        WarehouseTestHarness harness,
        Guid generation,
        long miniBosses,
        CancellationToken token
    )
    {
        await using var db = harness.CreateDbContext();
        var rows = await (
            from hero in db.HeroRankingSnapshots
            join stats in db.HeroDungeonStatistics
                on new { hero.GenerationId, hero.HeroId } equals new
                {
                    stats.GenerationId,
                    stats.HeroId,
                }
            where hero.GenerationId == generation
            select new
            {
                hero.Score,
                stats.BossesKilled,
                stats.SecondaryBossesKilled,
            }
        ).ToListAsync(token);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row =>
        {
            Assert.Equal(1, row.BossesKilled);
            Assert.Equal(miniBosses, row.SecondaryBossesKilled);
            Assert.Equal(100 + 50 + 5 + 2 * miniBosses, row.Score);
        });
    }

    [Fact]
    public async Task Increment_queued_before_counter_upgrade_replays_historical_combat()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var combat = EventFixtures.Load("combat-completed-won.json");
        await harness.RawEventStore.AppendAsync([FromEnvelope(combat, Origin)], token);
        await using var db = harness.CreateDbContext();
        var legacy = WarehouseRebuild.Increment(
            Cutoff,
            Cutoff,
            Guid.NewGuid(),
            Cutoff.AddMinutes(-1),
            [Origin.AddHours(1)]
        );
        db.WarehouseRebuilds.Add(legacy);
        // Earlier schedulers populated the counter version only once processing started.
        db.Entry(legacy).Property(r => r.HeroStatisticsVersion).CurrentValue = null;
        await db.SaveChangesAsync(token);

        await harness.RunAsync(10, token);
        var replay = await harness.GetRebuildAsync(legacy.Id);
        Assert.Equal(WarehouseRebuildStatus.Completed, replay.Status);
        Assert.Equal(HeroCounterDefinition.CurrentVersion, replay.HeroStatisticsVersion);
        Assert.Null(replay.BaseGenerationId);
        Assert.Null(replay.IncrementalFrom);
        Assert.Empty(replay.LateReceiptMilliseconds);
        Assert.Equal(1, replay.EventsProcessed);
        Assert.Equal(2, await db.HeroDungeonStatistics.CountAsync(s => s.BossesKilled == 1, token));
    }
}
