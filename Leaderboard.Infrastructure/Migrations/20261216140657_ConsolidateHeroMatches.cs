using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leaderboard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ConsolidateHeroMatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "dungeons_completed",
                table: "warehouse_hero_dungeon_statistics",
                type: "bigint",
                nullable: false,
                defaultValue: 0L
            );

            migrationBuilder.AddColumn<long>(
                name: "games_completed",
                table: "warehouse_hero_dungeon_statistics",
                type: "bigint",
                nullable: false,
                defaultValue: 0L
            );

            migrationBuilder.CreateTable(
                name: "warehouse_match_ends",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    received_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_warehouse_match_ends", x => x.message_id);
                }
            );

            migrationBuilder.CreateTable(
                name: "warehouse_run_participants",
                columns: table => new
                {
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hero_id = table.Column<string>(
                        type: "character varying(128)",
                        maxLength: 128,
                        nullable: false
                    ),
                    dungeon_id = table.Column<Guid>(type: "uuid", nullable: false),
                    game_session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    won = table.Column<bool>(type: "boolean", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_warehouse_run_participants", x => new
                    {
                        x.generation_id,
                        x.message_id,
                        x.hero_id,
                    });
                }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "warehouse_match_ends");

            migrationBuilder.DropTable(name: "warehouse_run_participants");

            migrationBuilder.DropColumn(
                name: "dungeons_completed",
                table: "warehouse_hero_dungeon_statistics"
            );

            migrationBuilder.DropColumn(
                name: "games_completed",
                table: "warehouse_hero_dungeon_statistics"
            );
        }
    }
}
