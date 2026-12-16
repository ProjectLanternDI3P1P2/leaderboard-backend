using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leaderboard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class IncrementalWarehouse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "history_generation_id",
                table: "warehouse_state",
                type: "uuid",
                nullable: true
            );

            migrationBuilder.AddColumn<Guid>(
                name: "base_generation_id",
                table: "warehouse_rebuilds",
                type: "uuid",
                nullable: true
            );

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "incremental_from",
                table: "warehouse_rebuilds",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<long[]>(
                name: "late_receipt_milliseconds",
                table: "warehouse_rebuilds",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'::bigint[]"
            );

            migrationBuilder.UpdateData(
                table: "warehouse_state",
                keyColumn: "id",
                keyValue: 1,
                column: "history_generation_id",
                value: null
            );

            migrationBuilder.CreateIndex(
                name: "ix_warehouse_run_participants_run",
                table: "warehouse_run_participants",
                columns: new[] { "generation_id", "dungeon_id", "game_session_id" }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_warehouse_run_participants_run",
                table: "warehouse_run_participants"
            );

            migrationBuilder.DropColumn(name: "history_generation_id", table: "warehouse_state");

            migrationBuilder.DropColumn(name: "base_generation_id", table: "warehouse_rebuilds");

            migrationBuilder.DropColumn(name: "incremental_from", table: "warehouse_rebuilds");

            migrationBuilder.DropColumn(
                name: "late_receipt_milliseconds",
                table: "warehouse_rebuilds"
            );
        }
    }
}
