using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leaderboard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RankingAndAchievements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var script in new[] { "Evidence", "Periods", "Achievements" })
            {
                using var stream =
                    typeof(RankingAndAchievements).Assembly.GetManifestResourceStream(
                        $"Leaderboard.Infrastructure.Migrations.Ranking.{script}.sql"
                    ) ?? throw new InvalidOperationException($"Missing migration {script}");
                using var reader = new StreamReader(stream);
                migrationBuilder.Sql(reader.ReadToEnd());
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP VIEW warehouse_ranking_achievement_statistics;
                DROP VIEW warehouse_ranking_achievements;
                DROP TABLE warehouse_ranking_achievement_rates;
                DROP FUNCTION warehouse_ranking_evaluate;
                DROP TABLE warehouse_ranking_grants;
                DROP TABLE warehouse_ranking_evaluations;
                DROP TABLE warehouse_ranking_rules;
                DROP FUNCTION warehouse_ranking_keep_rule;
                DROP VIEW warehouse_ranking_honours;
                DROP VIEW warehouse_ranking_trends;
                DROP FUNCTION warehouse_ranking_capture;
                DROP VIEW warehouse_ranking_run_scores;
                DROP VIEW warehouse_ranking_weights;
                DROP VIEW warehouse_ranking_contributions;
                DROP VIEW warehouse_ranking_current_periods;
                DROP VIEW warehouse_ranking_snapshots;
                DROP TABLE warehouse_ranking_entries;
                DROP VIEW warehouse_ranking_latest;
                DROP TABLE warehouse_ranking_periods;
                DROP VIEW warehouse_ranking_lobby_departures;
                DROP VIEW warehouse_ranking_hero_progression;
                DROP VIEW warehouse_ranking_fastest_boss;
                DROP VIEW warehouse_ranking_difficulty_statistics;
                DROP VIEW warehouse_ranking_difficulty_breakdown;
                DROP VIEW warehouse_ranking_run_context;
                DROP VIEW warehouse_ranking_monster_statistics;
                DROP VIEW warehouse_ranking_bestiary;
                DROP VIEW warehouse_ranking_combat_floors;
                DROP VIEW warehouse_ranking_combat_statistics;
                DROP VIEW warehouse_ranking_kills;
                DROP VIEW warehouse_ranking_monsters;
                DROP VIEW warehouse_ranking_fighters;
                DROP TABLE combat_acceptances;
                ALTER TABLE warehouse_action_facts DROP COLUMN evidence;
                """
            );
        }
    }
}
