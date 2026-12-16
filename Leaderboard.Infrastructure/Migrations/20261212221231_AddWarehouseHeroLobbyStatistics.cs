using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leaderboard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddWarehouseHeroLobbyStatistics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "includes_hero_lobby_statistics",
                table: "warehouse_rebuilds",
                type: "boolean",
                nullable: false,
                defaultValue: false
            );

            migrationBuilder.CreateTable(
                name: "warehouse_hero_lobby_statistics",
                columns: table => new
                {
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hero_id = table.Column<string>(
                        type: "character varying(128)",
                        maxLength: 128,
                        nullable: false
                    ),
                    lobbies_joined = table.Column<long>(type: "bigint", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_warehouse_hero_lobby_statistics", x => new
                    {
                        x.generation_id,
                        x.hero_id,
                    });
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_warehouse_rebuilds_generation_id",
                table: "warehouse_rebuilds",
                column: "generation_id"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "warehouse_hero_lobby_statistics");

            migrationBuilder.DropIndex(
                name: "IX_warehouse_rebuilds_generation_id",
                table: "warehouse_rebuilds"
            );

            migrationBuilder.DropColumn(
                name: "includes_hero_lobby_statistics",
                table: "warehouse_rebuilds"
            );
        }
    }
}
