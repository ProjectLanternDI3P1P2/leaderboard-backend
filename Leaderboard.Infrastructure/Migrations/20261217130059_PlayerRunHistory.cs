using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leaderboard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PlayerRunHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "abandoned",
                table: "warehouse_run_participants",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ended_at",
                table: "warehouse_run_participants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "final_floor",
                table: "warehouse_run_participants",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "player_name",
                table: "warehouse_hero_rankings",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_run_history_hero",
                table: "warehouse_run_participants",
                columns: new[] { "generation_id", "hero_id", "dungeon_id", "game_session_id" });

            migrationBuilder.CreateIndex(
                name: "IX_hero_xp_awards_run_id_session_id_hero_id",
                table: "hero_xp_awards",
                columns: new[] { "run_id", "session_id", "hero_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_run_history_hero",
                table: "warehouse_run_participants");

            migrationBuilder.DropIndex(
                name: "IX_hero_xp_awards_run_id_session_id_hero_id",
                table: "hero_xp_awards");

            migrationBuilder.DropColumn(
                name: "abandoned",
                table: "warehouse_run_participants");

            migrationBuilder.DropColumn(
                name: "ended_at",
                table: "warehouse_run_participants");

            migrationBuilder.DropColumn(
                name: "final_floor",
                table: "warehouse_run_participants");

            migrationBuilder.DropColumn(
                name: "player_name",
                table: "warehouse_hero_rankings");
        }
    }
}
