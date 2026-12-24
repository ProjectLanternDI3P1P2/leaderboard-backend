using Microsoft.EntityFrameworkCore.Migrations;

namespace Leaderboard.Infrastructure.Migrations;

public partial class StatisticsReliability : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (
            var script in new[] { "Collection", "Combat", "Equipment", "Ranking", "Achievements" }
        )
            migrationBuilder.Sql(Read(script));
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(Read("Rollback"));

    private static string Read(string name)
    {
        using var stream = typeof(StatisticsReliability).Assembly.GetManifestResourceStream(
            $"Leaderboard.Infrastructure.Migrations.Reliability.{name}.sql"
        ) ?? throw new InvalidOperationException($"Missing migration {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
