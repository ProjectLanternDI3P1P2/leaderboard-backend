using System.Text.Json;
using System.Text.Json.Nodes;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class AdvancedEvidenceTests
{
    private static readonly string[] HealingEffects = ["restore_hp", "regen_hp"];
    private static readonly GameEventEnvelope Start = EventFixtures.Load("run-started.json");
    private static readonly Actor First = Start.DungeonRunStarted.Participants[0];
    private static readonly Actor Second = Start.DungeonRunStarted.Participants[1];

    internal static RawEvent Batch(string service, params object[] records)
    {
        var envelope = EventFixtures.Load($"{service}-evidence-batch.json");
        envelope.MessageId = Guid.NewGuid().ToString();
        var body = envelope.EvidenceBatch;
        var array = new JsonArray();
        foreach (var record in records)
        {
            var row = JsonSerializer.SerializeToNode(record)!.AsObject();
            row["run_id"] = body.RunId;
            row["occurred_at"] = "2026-10-19T12:01:01Z";
            if (service == "rewards")
            {
                row["hero_id"] = body.HeroId;
                row["player_id"] = body.PlayerId;
            }
            array.Add(row);
        }
        body.RecordsJson = array.ToJsonString();
        Assert.Empty(GameEventContract.Validate(envelope));
        return FromEnvelope(envelope, Origin);
    }

    private static object Close(
        int effects = 0,
        int chests = 0,
        string[]? combats = null,
        int layouts = 0,
        int visits = 0,
        int moves = 0
    ) =>
        new
        {
            @event = "D14",
            expected_effect_count = effects,
            stream_seq = 1,
            revision = 1,
            complete = true,
            expected_combat_ids = combats ?? [],
            floor_count = 1,
            room_count = 3,
            streams = new Dictionary<string, int>
            {
                ["D11"] = effects,
                ["D05"] = chests,
                ["D06"] = layouts,
                ["D07"] = visits,
                ["D08"] = moves,
                ["D09"] = 0,
                ["D03"] = 0,
            }.Select(p => new
            {
                kind = p.Key,
                count = p.Value,
                first_seq = p.Value == 0 ? 0 : 1,
                last_seq = p.Value,
                revision = 1,
            }),
        };

    private static object Inventory(int uses = 0, int grants = 0, int revision = 1) =>
        new
        {
            @event = "R13",
            revision,
            complete = true,
            use_count = uses,
            refill_count = 0,
            combat_use_count = 0,
            exploration_use_count = uses,
            gear_change_count = 0,
            grant_line_count = grants,
            last_use_seq = uses,
            last_gear_seq = 0,
            last_grant_seq = grants,
        };

    internal static async Task PublishAsync(
        WarehouseTestHarness harness,
        params RawEvent[] messages
    )
    {
        var token = TestContext.Current.CancellationToken;
        await harness.RawEventStore.AppendAsync(
            [
                FromEnvelope(Start, Origin),
                FromEnvelope(EventFixtures.Load("run-ended-won.json"), Origin.AddSeconds(1)),
                XpAwarded(First.PlayerId, First.HeroId, 100, Origin),
                XpAwarded(Second.PlayerId, Second.HeroId, 100, Origin),
                .. messages,
            ],
            token
        );
        await using var db = harness.CreateDbContext();
        var request = WarehouseRebuild.Request(Origin.AddDays(30));
        db.WarehouseRebuilds.Add(request);
        await db.SaveChangesAsync(token);
        await harness.RunAsync(2, token);
        Assert.Equal(
            WarehouseRebuildStatus.Completed,
            (await harness.GetRebuildAsync(request.Id)).Status
        );
    }

    [Fact]
    public async Task Equipment_outside_a_run_keeps_its_owner_and_does_not_change_the_starting_loadout()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var envelope = EventFixtures.Load("rewards-evidence-batch.json");
        var anchor = envelope.EvidenceBatch;
        var definition = Guid.NewGuid().ToString();
        var instance = Guid.NewGuid().ToString();
        var change = new R06Record
        {
            HeroId = anchor.HeroId,
            PlayerId = anchor.PlayerId,
            OccurredAt = envelope.OccurredAt,
            EquipmentSeq = 1,
            ChangeId = Guid.NewGuid().ToString(),
            Change = "equipped",
            ItemId = definition,
            ItemInstanceId = instance,
            Slots =
            {
                new SlotChange { Code = "main_hand", AfterId = instance },
            },
        };
        envelope.TypedEvidence = new TypedEvidenceBatch
        {
            HeroId = anchor.HeroId,
            PlayerId = anchor.PlayerId,
            Records = { new EvidenceRecord { R06 = change } },
        };
        Assert.Null(envelope.EvidenceBatch);
        Assert.Empty(GameEventContract.Validate(envelope));
        var snapshot = Guid.NewGuid();
        var initial = new
        {
            @event = "R08",
            snapshot_id = snapshot,
            complete = true,
            revision = 1,
            effective_at = Origin,
            allowed_slots = new[] { "head" },
            slots = new[]
            {
                new
                {
                    slot = "head",
                    definition_id = Guid.NewGuid(),
                    instance_id = Guid.NewGuid(),
                    is_weapon = false,
                },
            },
        };
        var closure = JsonSerializer.SerializeToNode(Inventory())!.AsObject();
        closure["initial_snapshot_id"] = snapshot;
        closure["started_at"] = Origin;
        await PublishAsync(
            harness,
            FromEnvelope(envelope, Origin),
            Batch("rewards", initial, closure)
        );
        await using var db = harness.CreateDbContext();
        Assert.True(
            await db
                .Database.SqlQuery<bool>(
                    $"""
                    SELECT equipment_changes=1 AND distinct_equipped_items=2 AND slots_used=2 AND full_loadout=1 AS "Value"
                    FROM warehouse_gear_statistics WHERE hero_id={anchor.HeroId}
                    """
                )
                .SingleAsync(token)
        );
    }

    [Fact]
    public async Task All_126_advanced_metrics_are_available_from_the_warehouse()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await using var db = harness.CreateDbContext();
        var columns = await db
            .Database.SqlQueryRaw<string>(
                """
                SELECT DISTINCT column_name::text AS "Value" FROM information_schema.columns
                WHERE table_schema=current_schema() AND table_name LIKE 'warehouse_%'
                """
            )
            .ToListAsync(token);
        const string catalogue = """
            flawless_combat_wins low_hp_wins no_item_combat_wins no_skill_combat_wins no_timeout_wins
            final_boss_wins floor_guardians_defeated killing_blows boss_killing_blows assists
            max_kills_one_action actions_performed hero_turns basic_attacks defend_actions passes
            timed_out_turns timeout_rate skills_used skill_uses_by_id distinct_skills_used mana_spent
            max_mana_per_combat skill_targets_applied skill_targets_dodged max_skill_targets
            offensive_skills support_skills aoe_casts max_distinct_skills_run turn_response_time
            damage_dealt damage_taken max_hit max_action_damage max_combat_damage max_run_damage
            damage_per_turn damage_per_combat boss_damage basic_attack_damage skill_damage
            damage_per_mana hit_attempts hits_landed accuracy critical_hits critical_damage
            critical_rate best_critical_streak dodges dodge_rate best_dodge_streak defended_hits
            damage_prevented max_survived_hit min_hp_win_ratio healing_done ally_healing self_healing
            healing_received max_heal max_ally_healing_combat allies_healed emergency_heals
            mana_restored healing_per_mana support_wins overhealing buffs_applied floor_transitions
            floors_visited deepest_floor_alive rooms_explored rooms_by_type treasure_rooms
            secret_rooms secret_variants max_rooms_run exploration_rate full_floors
            full_exploration_wins steps unique_tiles backtrack_rate fewest_steps_win
            encounters_triggered mob_encounters_by_kind chests_opened max_chests_run all_chests_wins
            chests_skipped_wins rewards_earned items_received distinct_items rewards_by_source
            chest_claims boss_loot monster_loot unique_party_loot loot_by_rarity rare_or_better
            epic_or_better legendary_items distinct_legendaries items_by_category best_loot_run
            loot_pending_capacity equipment_changes equipment_replacements slots_used items_unequipped
            distinct_equipped_items full_loadout wins_by_weapon unarmed_wins consumables_used
            items_consumed exploration_consumables healing_potions mana_potions buff_potions
            consumables_by_item no_consumable_wins no_heal_wins no_damage_wins
            """;
        var keys = catalogue.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(126, keys.Distinct().Count());
        Assert.Empty(keys.Except(columns));
    }

    [Theory]
    [InlineData(false, 0, 1, 1)]
    [InlineData(false, 1, 1, null)]
    [InlineData(true, 0, null, null)]
    public async Task Explicit_zero_is_not_a_missing_combat_or_debit_and_unrelated_chests_do_not_block_it(
        bool missingCombat,
        int uses,
        int? damage,
        int? items
    )
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await PublishAsync(
            harness,
            Batch(
                "dungeon",
                Close(chests: 1, combats: missingCombat ? [Guid.NewGuid().ToString()] : [])
            ),
            Batch("rewards", Inventory(uses))
        );
        await using var db = harness.CreateDbContext();
        Assert.Equal(
            !missingCombat,
            await db
                .Database.SqlQuery<bool>(
                    $"""SELECT bool_and(confirmed) AS "Value" FROM warehouse_score_coverage WHERE hero_id={First.HeroId}"""
                )
                .SingleAsync(token)
        );
        async Task<long?> Value(string key) =>
            await db
                .Database.SqlQuery<long?>(
                    $"""
                    SELECT measured_value AS "Value" FROM warehouse_ranking_evaluations
                    WHERE hero_id={First.HeroId} AND achievement_id={key} AND superseded_by IS NULL
                    """
                )
                .SingleAsync(token);
        Assert.Null(await Value("chests_opened"));
        Assert.Equal((long?)damage, await Value("no_damage_wins"));
        Assert.Equal((long?)items, await Value("no_consumable_wins"));
        Assert.Equal(
            items ?? 0,
            await db
                .Database.SqlQueryRaw<int>(
                    """
                    SELECT count(*)::int AS "Value" FROM warehouse_ranking_grants WHERE achievement_id='no_consumable_wins'
                    """
                )
                .SingleAsync(token)
        );
    }

    [Fact]
    public async Task Net_zero_is_still_damage_and_healing_and_the_batch_anchor_is_not_the_recipient()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        object Effect(int seq, int before, int after) =>
            new
            {
                @event = "D11",
                stream_seq = seq,
                seq,
                hero_id = Second.HeroId,
                effect_id = Guid.NewGuid(),
                source_kind = "trap",
                hp_before = before,
                hp_after = after,
                mana_before = 0,
                mana_after = 0,
            };
        await PublishAsync(
            harness,
            Batch("dungeon", Close(2), Effect(1, 30, 20), Effect(2, 20, 30))
        );
        await using var db = harness.CreateDbContext();
        Assert.Equal(
            Second.HeroId,
            await db
                .Database.SqlQueryRaw<string>(
                    """
                    SELECT hero_id AS "Value" FROM warehouse_run_proofs WHERE damage=10 AND healing=10
                    """
                )
                .SingleAsync(token)
        );
        Assert.Equal(
            First.HeroId,
            await db
                .Database.SqlQueryRaw<string>(
                    """
                    SELECT hero_id AS "Value" FROM warehouse_clean_runs WHERE no_damage_wins=1 AND no_heal_wins=1
                    """
                )
                .SingleAsync(token)
        );
    }

    [Fact]
    public async Task Stack_delta_grant_lines_and_flask_debits_are_distinct_from_recharges_and_redelivery()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var item = Guid.NewGuid();
        var reward = Guid.NewGuid();
        object Grant(int seq, int quantity) =>
            new
            {
                @event = "R02",
                grant_line_id = Guid.NewGuid(),
                grant_seq = seq,
                reward_id = reward,
                item_id = item,
                quantity,
                rarity = "legendary",
                acquisition_kind = "loot",
                source_detail = "boss",
            };
        var facts = Batch(
            "rewards",
            Grant(1, 3),
            Grant(2, 2),
            new
            {
                @event = "R07",
                use_id = Guid.NewGuid(),
                item_id = item,
                context = "exploration",
                quantity = 2,
                use_seq = 1,
                effect_codes = HealingEffects,
                is_flask = true,
                remaining_quantity = 0,
            },
            Inventory(0, 0),
            Inventory(1, 2, 2)
        );
        await PublishAsync(
            harness,
            Batch("dungeon", Close()),
            facts,
            Redelivery(facts, Origin.AddSeconds(1))
        );
        await using var db = harness.CreateDbContext();
        Assert.True(
            await db
                .Database.SqlQueryRaw<bool>(
                    """
                    SELECT rewards_earned=1 AND distinct_items=1 AND items_received=5 AND legendary_items=5
                        AND best_loot_run=5 AND items_consumed=2 AND healing_potions=2 AND no_consumable_wins=0 AS "Value"
                    FROM warehouse_loot_statistics JOIN warehouse_use_statistics USING(hero_id) JOIN warehouse_clean_runs USING(hero_id)
                    """
                )
                .SingleAsync(token)
        );
    }

    [Fact]
    public async Task Visits_are_personal_ghosts_are_excluded_and_inaccessible_rooms_do_not_block_a_floor()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        object Visit(int seq, string key, bool ghost = false) =>
            new
            {
                @event = "D07",
                stream_seq = seq,
                hero_id = First.HeroId,
                floor_number = 1,
                room_key = key,
                is_ghost = ghost,
                movement_seq = seq,
            };
        object Step(int seq, bool ghost) =>
            new
            {
                seq,
                kind = "walk",
                is_ghost = ghost,
                from_x = seq - 1,
                from_y = 0,
                x = seq,
                y = 0,
            };
        await PublishAsync(
            harness,
            Batch(
                "dungeon",
                Close(layouts: 1, visits: 3, moves: 2),
                new
                {
                    @event = "D06",
                    stream_seq = 1,
                    floor_number = 1,
                    rooms = new[]
                    {
                        new
                        {
                            room_key = "a",
                            type = "start",
                            accessible = true,
                        },
                        new
                        {
                            room_key = "b",
                            type = "secret",
                            accessible = true,
                        },
                        new
                        {
                            room_key = "c",
                            type = "combat",
                            accessible = false,
                        },
                    },
                    chests = Array.Empty<object>(),
                },
                Visit(1, "a"),
                Visit(2, "a"),
                Visit(3, "b", true),
                new
                {
                    @event = "D08",
                    stream_seq = 1,
                    hero_id = First.HeroId,
                    floor_number = 1,
                    steps = new[] { Step(1, false), Step(2, true) },
                },
                new
                {
                    @event = "D08",
                    stream_seq = 2,
                    hero_id = Second.HeroId,
                    floor_number = 1,
                    steps = new[] { Step(1, false), Step(3, false) },
                }
            )
        );
        await using var db = harness.CreateDbContext();
        Assert.True(
            await db
                .Database.SqlQueryRaw<bool>(
                    """
                    SELECT rooms_explored=1 AND full_floors=1 AND secret_rooms=0 AND exploration_rate=1 AS "Value"
                    FROM warehouse_exploration
                    """
                )
                .SingleAsync(token)
        );
        Assert.Equal(
            First.HeroId,
            await db
                .Database.SqlQueryRaw<string>(
                    """
                    SELECT hero_id AS "Value" FROM warehouse_movement_statistics WHERE steps=1
                    """
                )
                .SingleAsync(token)
        );
        Assert.False(
            await db
                .Database.SqlQuery<bool>(
                    $"""
                    SELECT EXISTS(SELECT FROM warehouse_movement_statistics WHERE hero_id={Second.HeroId}) AS "Value"
                    """
                )
                .SingleAsync(token)
        );
    }
}
