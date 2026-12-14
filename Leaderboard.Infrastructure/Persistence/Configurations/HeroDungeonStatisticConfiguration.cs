using Leaderboard.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leaderboard.Infrastructure.Persistence.Configurations;

public sealed class HeroDungeonStatisticConfiguration
    : IEntityTypeConfiguration<HeroDungeonStatistic>
{
    public const string TableName = "warehouse_hero_dungeon_statistics";
    public const string CountColumn = "dungeons_started";

    public void Configure(EntityTypeBuilder<HeroDungeonStatistic> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(statistic => new { statistic.GenerationId, statistic.HeroId });
        builder.Property(statistic => statistic.GenerationId).HasColumnName("generation_id");
        builder.Property(statistic => statistic.HeroId).HasColumnName("hero_id").HasMaxLength(128);
        builder
            .Property(statistic => statistic.DungeonsStarted)
            .HasColumnName(CountColumn)
            .HasDefaultValue(0L);
    }
}
