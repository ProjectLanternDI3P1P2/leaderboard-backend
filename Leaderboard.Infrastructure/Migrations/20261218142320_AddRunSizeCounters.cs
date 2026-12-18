using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leaderboard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddRunSizeCounters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "runs_in_party",
                table: "warehouse_hero_dungeon_statistics",
                type: "bigint",
                nullable: false,
                defaultValue: 0L
            );

            migrationBuilder.AddColumn<long>(
                name: "runs_solo",
                table: "warehouse_hero_dungeon_statistics",
                type: "bigint",
                nullable: false,
                defaultValue: 0L
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "runs_in_party",
                table: "warehouse_hero_dungeon_statistics"
            );

            migrationBuilder.DropColumn(
                name: "runs_solo",
                table: "warehouse_hero_dungeon_statistics"
            );
        }
    }
}
