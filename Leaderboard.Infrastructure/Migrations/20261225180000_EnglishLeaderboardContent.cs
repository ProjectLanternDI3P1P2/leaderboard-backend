using Leaderboard.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Leaderboard.Infrastructure.Migrations;

[DbContext(typeof(LeaderboardDbContext))]
[Migration("20261225180000_EnglishLeaderboardContent")]
public sealed class EnglishLeaderboardContent : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            ALTER TABLE warehouse_ranking_rules DISABLE TRIGGER immutable_rule;
            UPDATE warehouse_ranking_rules r SET label=t.label_en
            FROM warehouse_achievement_text t
            WHERE r.achievement_id=t.achievement_id AND r.version=t.version
                AND r.label IS DISTINCT FROM t.label_en;
            ALTER TABLE warehouse_ranking_rules ENABLE TRIGGER immutable_rule;
            """
        );

        // Older binaries can still read the SQL result during a rolling update.
        migrationBuilder.Sql(
            JournalSql()
                .Replace(
                    "t.label_en,t.condition_fr",
                    "r.label,NULL::text",
                    StringComparison.Ordinal
                )
        );
        migrationBuilder.Sql(
            """
            ALTER TABLE warehouse_achievement_text
                DROP COLUMN label_en,
                DROP COLUMN condition_fr;
            """
        );
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Restore the old schema with the English copy.
        migrationBuilder.Sql(
            """
            ALTER TABLE warehouse_achievement_text
                ADD COLUMN label_en text,
                ADD COLUMN condition_fr text;
            UPDATE warehouse_achievement_text t
            SET label_en=r.label,condition_fr=t.condition_en
            FROM warehouse_ranking_rules r
            WHERE r.achievement_id=t.achievement_id AND r.version=t.version;
            ALTER TABLE warehouse_achievement_text
                ALTER COLUMN label_en SET NOT NULL,
                ALTER COLUMN condition_fr SET NOT NULL;
            """
        );
        migrationBuilder.Sql(JournalSql());
    }

    private static string JournalSql()
    {
        const string resource = "Leaderboard.Infrastructure.Migrations.Hybrid.Journal.sql";
        using var stream = typeof(EnglishLeaderboardContent).Assembly.GetManifestResourceStream(
            resource
        ) ?? throw new InvalidOperationException($"Missing achievement migration {resource}.");
        using var reader = new StreamReader(stream);
        return reader
            .ReadToEnd()
            .Replace("CREATE FUNCTION", "CREATE OR REPLACE FUNCTION", StringComparison.Ordinal);
    }
}
