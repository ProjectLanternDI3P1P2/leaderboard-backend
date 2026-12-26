using System.Text.Json;
using System.Text.Json.Nodes;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class CombatEvidenceTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Delayed_healing_keeps_its_author_and_flawless_requires_all_effects(
        bool typedBatch,
        bool typedHit
    )
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var win = EventFixtures.Load("combat-completed-won.json");
        var heroes = win.CombatCompleted.Result.Participants;
        await BossContributionTests.AcceptAsync(harness, win, token);
        win.CombatCompleted.Heroes[0].HpEnd = 100;
        win.CombatCompleted.Heroes[1].HpEnd = 80;
        var healer = heroes[0].HeroId;
        var ally = heroes[1].HeroId;
        var (batch, missingHit) = Details(win.CombatCompleted, typedBatch, typedHit);
        Assert.Empty(GameEventContract.Validate(batch));
        Assert.Empty(GameEventContract.Validate(missingHit));
        var details = FromEnvelope(batch, Origin);
        await harness.RawEventStore.AppendAsync(
            [
                .. heroes.Select(h => XpAwarded(h.PlayerId, h.HeroId, 10, Origin)),
                details,
                Redelivery(details, Origin.AddSeconds(1)),
                FromEnvelope(win, Origin.AddSeconds(2)),
            ],
            token
        );
        await harness.StartAsync(token);
        await harness.RunAsync(4, token);
        await using var db = harness.CreateDbContext();
        var queries = new HeroRankingQueries(db);
        async Task<bool> IsFlawlessAsync(string hero) =>
            (await queries.GetAchievementsAsync(hero, token))
                .Items.Single(x => x.StatKey == "flawless_combat_wins")
                .GrantedAt.HasValue;

        async Task<string> Reading(int category, string key)
        {
            var result = await queries.GetExplorerAsync(
                new(Guid.Parse(heroes[0].PlayerId), Guid.Parse(healer), category),
                token
            );
            return Assert.Single(result.Items.Single(item => item.Key == key).Values).Value;
        }

        // C10 promises five effects, but the boss's hit is missing. Neither hero
        // qualifies until the hole in C08 is filled, including the untouched hero.
        Assert.False(await IsFlawlessAsync(healer));
        Assert.False(await IsFlawlessAsync(ally));
        await harness.RawEventStore.AppendAsync(
            [FromEnvelope(missingHit, Origin.AddHours(1))],
            token
        );
        await harness.StartAsync(token);
        await harness.RunAsync(4, token);

        Assert.True(await IsFlawlessAsync(healer));
        Assert.Equal("1", await Reading(7, "flawless_combat_wins"));
        Assert.Equal("2", await Reading(9, "actions_performed"));
        Assert.Equal("100", await Reading(10, "damage_dealt"));
        Assert.Equal("10", await Reading(11, "ally_healing"));
        Assert.False(await IsFlawlessAsync(ally));
        Assert.True(
            await db
                .Database.SqlQuery<bool>(
                    $"""
                    SELECT action_seq=1 AND author={healer} AND recipient={ally}
                           AND healing=10 AND source_kind='periodic' AS "Value"
                    FROM warehouse_detail_impacts WHERE seq=3
                    """
                )
                .SingleAsync(token)
        );
        Assert.True(
            await db
                .Database.SqlQuery<bool>(
                    $"""
                    SELECT actions_performed=2 AND mana_spent=5 AND ally_healing=10 AND damage_dealt=100 AS "Value"
                    FROM warehouse_action_statistics JOIN warehouse_offense USING(hero_id)
                    WHERE hero_id={healer}
                    """
                )
                .SingleAsync(token)
        );
        Assert.True(
            await db
                .Database.SqlQuery<bool>(
                    $"""
                    SELECT damage_taken=30 AND healing_received=10 AND flawless_combat_wins=0 AS "Value"
                    FROM warehouse_defense WHERE hero_id={ally}
                    """
                )
                .SingleAsync(token)
        );
    }

    private static (GameEventEnvelope Batch, GameEventEnvelope MissingHit) Details(
        CombatCompleted completed,
        bool typedBatch,
        bool typedHit
    )
    {
        var batch = EventFixtures.Load("combat-evidence-batch.json");
        var result = completed.Result;
        var rows = new List<JsonObject>();
        JsonObject Add(string code, int seq, object fields)
        {
            var row = JsonSerializer.SerializeToNode(fields)!.AsObject();
            row["event"] = code;
            row["stream_seq"] = seq;
            row["run_id"] = result.DungeonId;
            row["combat_id"] = result.CombatId;
            row["occurred_at"] = "2026-10-19T12:01:00Z";
            rows.Add(row);
            return row;
        }

        string healer = Guid.NewGuid().ToString();
        string ally = Guid.NewGuid().ToString();
        string foe = result.MonsterResults[0].Monster.MonsterInstanceId;
        string boss = result.MonsterResults[1].Monster.MonsterInstanceId;
        object Hero(string fighter, Actor actor) =>
            new
            {
                fighter_id = fighter,
                kind = "hero",
                entity_id = actor.HeroId,
                hero_id = actor.HeroId,
                player_id = actor.PlayerId,
                hp_start = 100,
                hp_max = 100,
            };
        object Monster(string fighter, string rank) =>
            new
            {
                fighter_id = fighter,
                kind = "monster",
                rank,
                entity_id = Guid.NewGuid(),
                hp_start = 100,
                hp_max = 100,
            };
        Add(
            "C01",
            1,
            new
            {
                encounter_id = completed.EncounterId,
                room_id = Guid.NewGuid(),
                room_key = "f1/r0",
                floor_number = 1,
                fighters = new[]
                {
                    Hero(healer, result.Participants[0]),
                    Hero(ally, result.Participants[1]),
                    Monster(foe, "normal"),
                    Monster(boss, "boss"),
                },
            }
        );

        string[] actors = [healer, boss, ally, healer];
        for (int seq = 1; seq <= actors.Length; seq++)
        {
            var actor = actors[seq - 1];
            Guid command = Guid.NewGuid();
            Add(
                "C07",
                seq,
                new
                {
                    action_seq = seq,
                    turn_seq = seq,
                    command_id = command,
                    actor_fighter_id = actor,
                    origin = actor == boss ? "monster" : "human",
                    kind = seq == 1 ? "skill" : "attack",
                    applied = true,
                    mana_spent = seq == 1 ? 5 : 0,
                }
            );
            if (seq == 1)
                Add(
                    "C02",
                    1,
                    new
                    {
                        action_seq = 1,
                        actor_fighter_id = actor,
                        command_id = command,
                        skill_id = Guid.NewGuid(),
                        mana_spent = 5,
                        category = "heal",
                        target_mode = "single_ally",
                        targets = new[]
                        {
                            new { target_fighter_id = ally, resolution = "applied" },
                        },
                    }
                );
            if (actor != boss)
                Add(
                    "C09",
                    seq == 1 ? 1 : seq - 1,
                    new
                    {
                        turn_seq = seq,
                        action_seq = seq,
                        actor_fighter_id = actor,
                        resolution = "action",
                        started_at = "2026-10-19T12:00:00Z",
                        ended_at = "2026-10-19T12:01:00Z",
                    }
                );
        }

        JsonObject Impact(int seq, int action, string target, string kind, int before, int after) =>
            Add(
                "C08",
                seq,
                new
                {
                    effect_seq = seq,
                    action_seq = action,
                    source_fighter_id = actors[action - 1],
                    target_fighter_id = target,
                    kind,
                    source_kind = action == 1 ? "skill" : "attack",
                    resolution = "applied",
                    hp_before = before,
                    hp_after = after,
                    hp_max = 100,
                    mana_before = 0,
                    mana_after = 0,
                    critical = false,
                    defending = false,
                    caused_ko = after == 0,
                }
            );
        Impact(1, 1, ally, "regeneration", 100, 100);
        var hit = Impact(2, 2, ally, "damage", 100, 70);
        var tick = Impact(3, 1, ally, "heal", 70, 80);
        tick["source_kind"] = "periodic";
        tick["source_effect_seq"] = 1;
        Impact(4, 3, boss, "damage", 100, 0);
        Impact(5, 4, foe, "damage", 100, 0);
        var close = Add(
            "C10",
            1,
            new
            {
                revision = 1,
                complete = true,
                fighter_count = 4,
                effects_verified = true,
                expected_effect_count = 5,
            }
        );
        foreach (
            var (name, n) in new[]
            {
                ("start", 1),
                ("action", 4),
                ("effect", 5),
                ("skill", 1),
                ("turn", 3),
                ("item_use", 0),
            }
        )
        {
            close[$"{name}_count"] = n;
            close[$"first_{name}_seq"] = n == 0 ? 0 : 1;
            close[$"last_{name}_seq"] = n;
        }

        rows.Remove(hit);
        var missing = batch.Clone();
        missing.MessageId = Guid.NewGuid().ToString();
        SetRecords(batch, rows, typedBatch);
        SetRecords(missing, [hit], typedHit);
        return (batch, missing);
    }

    private static void SetRecords(GameEventEnvelope envelope, List<JsonObject> rows, bool typed)
    {
        var anchor = envelope.EvidenceBatch;
        if (!typed)
        {
            anchor.RecordsJson = JsonSerializer.Serialize(rows);
            return;
        }

        envelope.TypedEvidence = new TypedEvidenceBatch
        {
            RunId = anchor.RunId,
            CombatId = anchor.CombatId,
            HeroId = anchor.HeroId,
            PlayerId = anchor.PlayerId,
            Records = { rows.Select(row => CollectionRecords.ReadEvidence(row.ToJsonString())) },
        };
        Assert.Null(envelope.EvidenceBatch);
    }
}
