using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leaderboard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PublishRankingScores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ranking_rules",
                table: "warehouse_state",
                type: "text",
                nullable: true
            );

            migrationBuilder.AddColumn<long>(
                name: "score",
                table: "warehouse_hero_rankings",
                type: "bigint",
                nullable: true
            );

            migrationBuilder.AddColumn<long>(
                name: "bosses_killed",
                table: "warehouse_hero_dungeon_statistics",
                type: "bigint",
                nullable: false,
                defaultValue: 0L
            );

            migrationBuilder.AddColumn<long>(
                name: "secondary_bosses_killed",
                table: "warehouse_hero_dungeon_statistics",
                type: "bigint",
                nullable: false,
                defaultValue: 0L
            );

            migrationBuilder.UpdateData(
                table: "warehouse_state",
                keyColumn: "id",
                keyValue: 1,
                column: "ranking_rules",
                value: null
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "ranking_rules", table: "warehouse_state");

            migrationBuilder.DropColumn(name: "score", table: "warehouse_hero_rankings");

            migrationBuilder.DropColumn(
                name: "bosses_killed",
                table: "warehouse_hero_dungeon_statistics"
            );

            migrationBuilder.DropColumn(
                name: "secondary_bosses_killed",
                table: "warehouse_hero_dungeon_statistics"
            );
        }
    }
}
