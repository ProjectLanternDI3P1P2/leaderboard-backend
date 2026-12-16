using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leaderboard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddHeroDungeonStatistics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "hero_statistics_version",
                table: "warehouse_rebuilds",
                type: "integer",
                nullable: true
            );

            migrationBuilder.CreateTable(
                name: "warehouse_hero_dungeon_statistics",
                columns: table => new
                {
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hero_id = table.Column<string>(
                        type: "character varying(128)",
                        maxLength: 128,
                        nullable: false
                    ),
                    dungeons_started = table.Column<long>(
                        type: "bigint",
                        nullable: false,
                        defaultValue: 0L
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_warehouse_hero_dungeon_statistics", x => new
                    {
                        x.generation_id,
                        x.hero_id,
                    });
                }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "warehouse_hero_dungeon_statistics");

            migrationBuilder.DropColumn(
                name: "hero_statistics_version",
                table: "warehouse_rebuilds"
            );
        }
    }
}
