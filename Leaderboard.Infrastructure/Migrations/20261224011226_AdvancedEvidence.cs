using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leaderboard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AdvancedEvidence : Migration
    {
        private static string Read(string path)
        {
            using var stream = typeof(AdvancedEvidence).Assembly.GetManifestResourceStream(
                $"Leaderboard.Infrastructure.Migrations.{path}.sql"
            ) ?? throw new InvalidOperationException($"Missing migration {path}");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        // Reuse the immutable evaluator from the preceding migration. Only its
        // source of measurements changes. Grants and version history stay intact.
        private static string Evaluator(bool advanced)
        {
            var script = Read("Ranking.Achievements");
            var start = script.IndexOf(
                "CREATE FUNCTION warehouse_ranking_evaluate",
                StringComparison.Ordinal
            );
            const string endMarker = "END $$;";
            var end = script.IndexOf(endMarker, start, StringComparison.Ordinal) + endMarker.Length;
            var evaluator = script[start..end]
                .Replace("CREATE FUNCTION", "CREATE OR REPLACE FUNCTION");
            if (!advanced)
                return evaluator;
            const string source = "FROM measures m CROSS JOIN";
            const string lookup = "to_jsonb(m)->>replace";
            if (!evaluator.Contains(source) || !evaluator.Contains(lookup))
                throw new InvalidOperationException("Unexpected achievement evaluator");
            return evaluator
                .Replace(
                    source,
                    "FROM measures m LEFT JOIN warehouse_advanced_progress p USING(hero_id) CROSS JOIN"
                )
                .Replace(lookup, "(to_jsonb(m) || coalesce(to_jsonb(p),'{}'::jsonb))->>replace");
        }

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (
                var script in new[] { "Streams", "Combat", "Exploration", "Inventory", "Progress" }
            )
                migrationBuilder.Sql(Read($"Evidence.{script}"));
            migrationBuilder.Sql(Evaluator(true));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Evaluator(false));
            // Foreign keys deliberately prevent rollback over a published grant or evaluation.
            migrationBuilder.Sql(
                """
                ALTER TABLE warehouse_ranking_rules DISABLE TRIGGER immutable_rule;
                DELETE FROM warehouse_ranking_rules WHERE version=1 AND achievement_id IN (
                    'flawless_combat_wins',
                    'no_damage_wins',
                    'no_consumable_wins',
                    'max_kills_one_action',
                    'critical_hits',
                    'best_dodge_streak',
                    'emergency_heals',
                    'ally_healing',
                    'secret_rooms',
                    'full_floors',
                    'chests_opened',
                    'legendary_items',
                    'distinct_items'
                );
                ALTER TABLE warehouse_ranking_rules ENABLE TRIGGER immutable_rule;
                DROP FUNCTION warehouse_refresh_evidence;
                DROP TABLE warehouse_advanced_progress;
                DROP VIEW warehouse_clean_runs;
                DROP VIEW warehouse_run_proofs;
                DROP VIEW warehouse_unarmed;
                DROP VIEW warehouse_weapon_wins;
                DROP VIEW warehouse_gear_statistics;
                DROP VIEW warehouse_gear_operations;
                DROP VIEW warehouse_initial_gear;
                DROP VIEW warehouse_inventory_runs;
                DROP VIEW warehouse_applied_items;
                DROP VIEW warehouse_consumable_breakdown;
                DROP VIEW warehouse_use_statistics;
                DROP VIEW warehouse_debits;
                DROP VIEW warehouse_claim_statistics;
                DROP VIEW warehouse_loot_breakdown;
                DROP VIEW warehouse_loot_statistics;
                DROP VIEW warehouse_grant_lines;
                DROP VIEW warehouse_chest_statistics;
                DROP VIEW warehouse_encounter_statistics;
                DROP VIEW warehouse_mob_breakdown;
                DROP VIEW warehouse_encounters;
                DROP VIEW warehouse_step_records;
                DROP VIEW warehouse_movement_statistics;
                DROP VIEW warehouse_movement_runs;
                DROP VIEW warehouse_exploration;
                DROP VIEW warehouse_room_breakdown;
                DROP VIEW warehouse_room_visits;
                DROP VIEW warehouse_layouts;
                DROP VIEW warehouse_floor_statistics;
                DROP VIEW warehouse_damage_ratios;
                DROP VIEW warehouse_defense;
                DROP VIEW warehouse_incoming;
                DROP VIEW warehouse_offense;
                DROP VIEW warehouse_skill_statistics;
                DROP VIEW warehouse_skill_breakdown;
                DROP VIEW warehouse_turn_response;
                DROP VIEW warehouse_action_statistics;
                DROP VIEW warehouse_detail_skills;
                DROP FUNCTION warehouse_verify_fights;
                DROP TABLE warehouse_fight_proof;
                DROP VIEW warehouse_detail_impacts;
                DROP VIEW warehouse_detail_actions;
                DROP VIEW warehouse_detail_rosters;
                DROP VIEW warehouse_detail_cast;
                DROP VIEW warehouse_detail_runs;
                DROP TABLE warehouse_detail_status;
                DROP VIEW warehouse_detail_checks;
                DROP VIEW warehouse_detail_closures;
                DROP VIEW warehouse_details;
                DROP TRIGGER unpack_details ON warehouse_action_facts;
                DROP FUNCTION warehouse_unpack_details;
                DROP TABLE warehouse_detail_records;
                """
            );
        }
    }
}
