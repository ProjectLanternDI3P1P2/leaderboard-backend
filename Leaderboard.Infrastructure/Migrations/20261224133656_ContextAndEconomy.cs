using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leaderboard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ContextAndEconomy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var name in new[] { "Sessions", "Catalogues", "Wallet" })
            {
                using var stream = typeof(ContextAndEconomy).Assembly.GetManifestResourceStream(
                    $"Leaderboard.Infrastructure.Migrations.Context.{name}.sql"
                ) ?? throw new InvalidOperationException($"Missing context projection {name}");
                using var reader = new StreamReader(stream);
                migrationBuilder.Sql(reader.ReadToEnd());
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP VIEW warehouse_wallet_sources;
                DROP VIEW warehouse_wallet_statistics;
                DROP VIEW warehouse_wallet_entries;
                DROP VIEW warehouse_gear_rarity;
                DROP VIEW warehouse_item_collection;
                DROP VIEW warehouse_item_definitions;
                DROP VIEW warehouse_bestiary_collection;
                DROP VIEW warehouse_catalogues;
                DROP VIEW warehouse_activity_runs;
                DROP VIEW warehouse_gate_statistics;
                DROP VIEW warehouse_context_streams;
                DROP VIEW warehouse_matchmaking_statistics;
                DROP VIEW warehouse_lobby_start_rates;
                DROP VIEW warehouse_closed_lobbies;
                DROP VIEW warehouse_context_events;
                DROP TABLE warehouse_context_records;
                """
            );
        }
    }
}
