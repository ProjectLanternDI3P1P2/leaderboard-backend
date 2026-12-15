using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leaderboard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CreditXpByCombat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_hero_xp_awards_hero_id_run_id",
                table: "hero_xp_awards"
            );

            migrationBuilder.AddColumn<Guid>(
                name: "combat_id",
                table: "hero_xp_awards",
                type: "uuid",
                nullable: true
            );

            migrationBuilder.AddColumn<Guid>(
                name: "level_up_id",
                table: "hero_xp_awards",
                type: "uuid",
                nullable: true
            );

            migrationBuilder.AddColumn<int>(
                name: "new_level",
                table: "hero_xp_awards",
                type: "integer",
                nullable: true
            );

            migrationBuilder.AddColumn<int>(
                name: "previous_level",
                table: "hero_xp_awards",
                type: "integer",
                nullable: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_hero_xp_awards_combat_id_hero_id",
                table: "hero_xp_awards",
                columns: new[] { "combat_id", "hero_id" },
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_hero_xp_awards_combat_id_hero_id",
                table: "hero_xp_awards"
            );

            migrationBuilder.DropColumn(name: "combat_id", table: "hero_xp_awards");

            migrationBuilder.DropColumn(name: "level_up_id", table: "hero_xp_awards");

            migrationBuilder.DropColumn(name: "new_level", table: "hero_xp_awards");

            migrationBuilder.DropColumn(name: "previous_level", table: "hero_xp_awards");

            migrationBuilder.CreateIndex(
                name: "IX_hero_xp_awards_hero_id_run_id",
                table: "hero_xp_awards",
                columns: new[] { "hero_id", "run_id" },
                unique: true
            );
        }
    }
}
