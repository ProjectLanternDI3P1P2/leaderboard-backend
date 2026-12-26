using Google.Protobuf.WellKnownTypes;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class PublicationTests
{
    private static readonly DateTimeOffset Monday = new(2026, 10, 5, 0, 0, 0, TimeSpan.Zero);

    private static async Task PublishAsync(
        WarehouseTestHarness harness,
        DateTimeOffset cutoff,
        CancellationToken token
    )
    {
        await using var db = harness.CreateDbContext();
        var request = WarehouseRebuild.Request(cutoff);
        db.WarehouseRebuilds.Add(request);
        await db.SaveChangesAsync(token);
        await harness.RunAsync(2, token);
        Assert.Equal(
            WarehouseRebuildStatus.Completed,
            (await harness.GetRebuildAsync(request.Id)).Status
        );
    }

    [Fact]
    public async Task Imported_level_and_late_departure_do_not_create_activity_or_regress_a_victory()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var hero = Guid.NewGuid().ToString();
        RawEvent Decision(string reason, uint after, int minute)
        {
            var e = EventFixtures.Load("dungeon-progress-recorded.json");
            e.MessageId = Guid.NewGuid().ToString();
            e.OccurredAt = Timestamp.FromDateTimeOffset(Monday.AddMinutes(minute));
            var p = e.DungeonProgressRecorded;
            p.HeroId = hero;
            p.PlayerId = Ari;
            p.RunId = Guid.NewGuid().ToString();
            p.DungeonLevelBefore = 3;
            p.DungeonLevelAfter = after;
            p.Reason = reason;
            p.Eligible = reason == "victory";
            if (reason == "baseline")
            {
                p.ClearRunId();
                p.ClearGameSessionId();
            }
            Assert.Empty(GameEventContract.Validate(e));
            return FromEnvelope(e, Monday.AddMinutes(minute));
        }
        await harness.RawEventStore.AppendAsync(
            [Decision("baseline", 3, 1), Decision("victory", 4, 2), Decision("left", 3, 3)],
            token
        );
        await PublishAsync(harness, Monday.AddMinutes(4), token);
        await using var db = harness.CreateDbContext();
        Assert.True(
            await db
                .Database.SqlQuery<bool>(
                    $"""
                    SELECT dungeon_level=4 AND difficulty_levels_gained=1 AS "Value"
                    FROM warehouse_ranking_hero_progression WHERE hero_id={hero}
                    """
                )
                .SingleAsync(token)
        );
        Assert.Equal(
            2L,
            await db
                .Database.SqlQuery<long>(
                    $"""
                    SELECT total_actions AS "Value" FROM warehouse_player_statistics WHERE player_id={Ari}
                    """
                )
                .SingleAsync(token)
        );
    }

    [Fact]
    public async Task Priority_contract_exposes_52_SQL_sources_and_two_Player_profile_fields()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await using var db = harness.CreateDbContext();
        var columns = await db
            .Database.SqlQueryRaw<string>(
                """
                SELECT table_name||'.'||column_name AS "Value" FROM information_schema.columns
                WHERE table_schema=current_schema() AND table_name LIKE 'warehouse_%'
                """
            )
            .ToListAsync(token);
        var required = new Dictionary<string, string>
        {
            ["rank_statistics"] =
                "score total_xp level last_activity_at rank class_rank ranked_heroes share_outranked",
            ["ranking_current_periods"] = "period_score period_xp period_wins period_runs",
            ["run_starts"] = "dungeons_started runs_solo runs_in_party",
            ["run_statistics"] =
                "games_completed dungeons_completed runs_lost runs_abandoned deepest_floor last_run_at loss_rate abandonment_rate best_win_streak best_run_xp solo_completed party_completed solo_wins party_wins solo_win_rate party_win_rate",
            ["hero_runs"] = "final_floor run_ended_at run_xp party_size",
            ["hero_progress"] = "xp_into_level xp_for_next_level xp_remaining",
            ["xp_statistics"] = "last_combat_xp",
            ["ranking_hero_progression"] = "dungeon_level",
            ["ranking_run_context"] = "run_difficulty",
            ["ranking_difficulty_statistics"] = "highest_difficulty_won",
            ["lobby_statistics"] = "lobbies_joined",
            ["ranking_combat_statistics"] =
                "combats_fought combats_won combats_lost combat_win_rate knockouts bosses_killed secondary_bosses_killed monsters_defeated",
        };
        var keys = required
            .SelectMany(pair => pair.Value.Split(' ').Select(key => $"warehouse_{pair.Key}.{key}"))
            .ToArray();
        // 51 source columns, the win rate computed from wins and completed games,
        // and the two account counters owned by Player.
        Assert.Equal(51, keys.Length);
        Assert.Empty(keys.Except(columns));
        var profile = new Leaderboard.Application.Features.HeroRanking.PlayerProfile(
            "Test",
            null,
            3,
            101,
            [],
            [],
            0,
            1,
            20,
            false
        );
        Assert.Equal(3, profile.NewGamePlusLevel);
        Assert.Equal(101, profile.CompletedSessionCount);
    }

    [Fact]
    public async Task Monday_is_exclusive_for_the_previous_week_and_only_late_facts_reopen_it()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await using var db = harness.CreateDbContext();
        var queries = new HeroRankingQueries(db);
        var hero = Guid.NewGuid().ToString();
        var other = Guid.NewGuid().ToString();
        RawEvent Award(
            string id,
            ulong amount,
            ulong total,
            DateTimeOffset at,
            DateTimeOffset received
        )
        {
            var e = EventFixtures.Load("xp-awarded.json");
            e.MessageId = Guid.NewGuid().ToString();
            e.OccurredAt = Timestamp.FromDateTimeOffset(at);
            e.XpAwarded.Actor.HeroId = id;
            e.XpAwarded.Actor.PlayerId = id == hero ? Ari : Bo;
            e.XpAwarded.XpAwardId = Guid.NewGuid().ToString();
            e.XpAwarded.Amount = amount;
            e.XpAwarded.TotalXpAfter = total;
            return FromEnvelope(e, received);
        }
        await harness.RawEventStore.AppendAsync(
            [
                Award(hero, 90, 90, Monday.AddSeconds(-1), Monday),
                Award(hero, 10, 100, Monday, Monday.AddSeconds(1)),
                Award(other, 20, 20, Monday, Monday.AddSeconds(2)),
            ],
            token
        );
        await PublishAsync(harness, Monday.AddHours(1), token);
        Assert.Null((await queries.GetDetailAsync(hero, token))!.CreatedAt);
        var page = await queries.GetPageAsync(
            new HeroRankingRequest(Ari, null, "week", null, "score", 1, 1),
            token
        );
        Assert.Equal(Monday, page.PeriodInfo!.StartAt);
        Assert.Equal(Monday.AddDays(7), page.PeriodInfo.EndAt);
        Assert.Equal(20, Assert.Single(page.Entries).TotalXp);
        Assert.Equal(10, Assert.Single(page.Me).Score);
        Assert.Equal(2, Assert.Single(page.Me).Rank);
        var season = await queries.GetPublicAsync(null, "season", null, "score", 1, 50, token);
        Assert.Equal(100, season.Entries[0].TotalXp);
        async Task<int> ClosedRevision() =>
            await db
                .Database.SqlQuery<int>(
                    $"""
                    SELECT revision AS "Value" FROM warehouse_ranking_latest WHERE kind='week' AND final AND end_at={Monday}
                    """
                )
                .SingleAsync(token);
        Assert.Equal(1, await ClosedRevision());
        await harness.RawEventStore.AppendAsync(
            [Award(hero, 1200, 1300, Monday.AddHours(2), Monday.AddHours(2))],
            token
        );
        await PublishAsync(harness, Monday.AddHours(3), token);
        Assert.Equal(1, await ClosedRevision());
        var revised = await queries.GetPublicAsync(null, "week", null, "score", 1, 50, token);
        Assert.Equal(1, revised.Entries[0].RankDelta);
        Assert.Equal(1210, revised.Entries[0].Score);

        await harness.RawEventStore.AppendAsync(
            [Award(hero, 30, 1330, Monday.AddMinutes(-3), Monday.AddHours(4))],
            token
        );
        await PublishAsync(harness, Monday.AddHours(5), token);
        Assert.Equal(2, await ClosedRevision());
        Assert.Equal(
            120,
            await db
                .Database.SqlQuery<long>(
                    $"""
                    SELECT xp AS "Value" FROM warehouse_ranking_entries JOIN warehouse_ranking_latest USING(snapshot_id)
                    WHERE kind='week' AND final AND hero_id={hero}
                    """
                )
                .SingleAsync(token)
        );
        Assert.Equal(
            1,
            await db
                .Database.SqlQuery<int>(
                    $"""
                    SELECT level AS "Value" FROM warehouse_ranking_entries JOIN warehouse_ranking_latest USING(snapshot_id)
                    WHERE kind='week' AND final AND hero_id={hero}
                    """
                )
                .SingleAsync(token)
        );
        Assert.True(
            await db
                .Database.SqlQueryRaw<bool>(
                    "SELECT EXISTS(SELECT FROM warehouse_ranking_honours) AS \"Value\""
                )
                .SingleAsync(token)
        );
    }

    [Theory]
    [InlineData("ko", true)]
    [InlineData("left", false)]
    [InlineData("unknown", false)]
    public async Task Only_a_proven_knockout_unlocks_last_survivor_and_the_first_grant_survives_retirement(
        string outcome,
        bool unlocked
    )
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var start = EventFixtures.Load("run-started.json");
        var end = EventFixtures.Load("run-ended-won.json");
        start.OccurredAt = Timestamp.FromDateTimeOffset(Origin);
        end.OccurredAt = Timestamp.FromDateTimeOffset(Origin.AddMinutes(2));
        var s = start.DungeonRunStarted;
        s.DungeonLevel = 7;
        s.Origin = "matchmaking";
        var winner = s.Participants[0];
        var ally = s.Participants[1];
        foreach (var actor in s.Participants)
            s.Roster.Add(
                new StartingHero
                {
                    HeroId = actor.HeroId,
                    ClassCode = "mage",
                    DungeonLevelAtStart = 4,
                    HeroLevelAtStart = 12,
                }
            );
        var terminal = end.DungeonRunEnded;
        terminal.Participants.RemoveAt(1);
        terminal.Complete = outcome != "unknown";
        terminal.Evidence.Add(new FinalHero { HeroId = winner.HeroId, FinalState = "standing" });
        terminal.Evidence.Add(new FinalHero { HeroId = ally.HeroId, FinalState = outcome });
        var progress = EventFixtures.Load("dungeon-progress-recorded.json");
        progress.OccurredAt = Timestamp.FromDateTimeOffset(Origin.AddMinutes(3));
        progress.DungeonProgressRecorded.RunId = s.DungeonId;
        progress.DungeonProgressRecorded.DungeonLevelBefore = 4;
        progress.DungeonProgressRecorded.DungeonLevelAfter = 5;
        await harness.RawEventStore.AppendAsync(
            [
                HeroCreated(winner.PlayerId, winner.HeroId, Origin),
                HeroCreated(ally.PlayerId, ally.HeroId, Origin),
                FromEnvelope(start, Origin),
                FromEnvelope(end, Origin.AddMinutes(2)),
                FromEnvelope(progress, Origin.AddMinutes(3)),
            ],
            token
        );
        await PublishAsync(harness, Monday, token);
        await using var db = harness.CreateDbContext();
        var queries = new HeroRankingQueries(db);
        Assert.Equal(
            Origin.AddSeconds(-1),
            (await queries.GetDetailAsync(winner.HeroId, token))!.CreatedAt
        );
        var items = (await queries.GetAchievementsAsync(winner.HeroId, token)).Items;
        async Task<string> Scalar(int category, string key)
        {
            var result = await queries.GetExplorerAsync(
                new(Guid.Parse(winner.PlayerId), Guid.Parse(winner.HeroId), category),
                token
            );
            return Assert.Single(result.Items.Single(item => item.Key == key).Values).Value;
        }
        Assert.Equal("1", await Scalar(2, "dungeons_completed"));
        Assert.Equal("5", await Scalar(4, "dungeon_level"));
        Assert.Equal("1", await Scalar(5, "party_wins"));
        var journal = await queries.GetExplorerAsync(
            new(Guid.Parse(winner.PlayerId), Guid.Parse(winner.HeroId), 17),
            token
        );
        var dates = journal.Items.Single(i => i.Key == "achievement_unlocked_at").Values;
        var victory = Assert.Single(dates, reading => reading.Label == "Victorious return · v1");
        Assert.Equal(
            items.Single(i => i.StatKey == "dungeons_completed").GrantedAt,
            DateTimeOffset.Parse(victory.Value)
        );
        Assert.Equal(36, items.Count);
        Assert.Equal(
            unlocked,
            items.Single(i => i.StatKey == "last_survivor_wins").GrantedAt.HasValue
        );
        Assert.NotNull(items.Single(i => i.StatKey == "above_level_wins").GrantedAt);
        var grant = items.Single(i => i.StatKey == "dungeons_completed");
        Assert.NotNull(grant.GrantedAt);
        Assert.Equal(0.5, grant.UnlockRate);
        Assert.Equal(
            5,
            await db
                .Database.SqlQuery<long>(
                    $"""
                    SELECT dungeon_level AS "Value" FROM warehouse_ranking_hero_progression WHERE hero_id={winner.HeroId}
                    """
                )
                .SingleAsync(token)
        );
        Assert.True(
            await db
                .Database.SqlQuery<bool>(
                    $"""
                    SELECT achievement_progress IS NULL AS "Value" FROM warehouse_ranking_achievements WHERE hero_id={winner.HeroId} AND stat_key='bosses_killed'
                    """
                )
                .SingleAsync(token)
        );
        await db.Database.ExecuteSqlAsync(
            $"""
            UPDATE warehouse_ranking_rules SET retired_at={Monday} WHERE stat_key='dungeons_completed'
            """,
            token
        );
        await PublishAsync(harness, Monday.AddDays(1), token);
        var retired = (await queries.GetAchievementsAsync(winner.HeroId, token)).Items.Single(i =>
            i.StatKey == grant.StatKey
        );
        Assert.True(retired.Retired);
        Assert.Equal(grant.GrantedAt, retired.GrantedAt);
        Assert.Equal(
            72,
            await db
                .Database.SqlQueryRaw<int>(
                    "SELECT count(*)::int AS \"Value\" FROM warehouse_ranking_evaluations"
                )
                .SingleAsync(token)
        );
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO warehouse_ranking_rules(achievement_id,version,label,stat_key,target,required_streams,active_from)
            VALUES ('dungeons_completed',2,'Second threshold','dungeons_completed',2,ARRAY['D01','D02'],{Monday.AddDays(
                1
            )})
            """,
            token
        );
        await PublishAsync(harness, Monday.AddDays(2), token);
        var retained = (await queries.GetAchievementsAsync(winner.HeroId, token)).Items.Single(i =>
            i.StatKey == grant.StatKey
        );
        Assert.Equal(grant.GrantedAt, retained.GrantedAt);
        Assert.Equal(1, retained.Version);
        Assert.Equal(1, retained.Target);
    }
}
