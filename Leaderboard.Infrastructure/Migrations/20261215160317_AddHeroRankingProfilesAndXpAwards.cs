using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leaderboard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddHeroRankingProfilesAndXpAwards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "hero_name",
                table: "warehouse_hero_rankings",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true
            );

            migrationBuilder.CreateTable(
                name: "hero_xp_awards",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    hero_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    total_xp_after = table.Column<long>(type: "bigint", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                    published_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: true
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hero_xp_awards", x => x.id);
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_hero_xp_awards_hero_id_run_id",
                table: "hero_xp_awards",
                columns: new[] { "hero_id", "run_id" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_hero_xp_awards_hero_id_total_xp_after",
                table: "hero_xp_awards",
                columns: new[] { "hero_id", "total_xp_after" }
            );

            migrationBuilder.CreateIndex(
                name: "ix_hero_xp_awards_pending",
                table: "hero_xp_awards",
                column: "id",
                filter: "published_at IS NULL"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "hero_xp_awards");

            migrationBuilder.DropColumn(name: "hero_name", table: "warehouse_hero_rankings");
        }
    }
}
