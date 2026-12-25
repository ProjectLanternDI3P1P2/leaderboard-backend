using Microsoft.EntityFrameworkCore.Migrations;

namespace Leaderboard.Infrastructure.Migrations;

public partial class HybridAchievements : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (
            var script in new[]
            {
                "Schema",
                "HeroCatalogue",
                "PlayerCatalogue",
                "PlayerProgress",
                "PlayerEvaluation",
                "HeroEvaluation",
                "Journal",
            }
        )
            migrationBuilder.Sql(Read(script));
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(Read("Rollback"));

    private static string Read(string name)
    {
        using var stream = typeof(HybridAchievements).Assembly.GetManifestResourceStream(
            $"Leaderboard.Infrastructure.Migrations.Hybrid.{name}.sql"
        ) ?? throw new InvalidOperationException($"Missing achievement migration {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
