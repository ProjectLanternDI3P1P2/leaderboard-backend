using Leaderboard.Domain.Entities;
using Leaderboard.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leaderboard.Infrastructure.Persistence.Configurations;

public sealed class HeroDungeonStatisticConfiguration
    : IEntityTypeConfiguration<HeroDungeonStatistic>
{
    public const string TableName = "warehouse_hero_dungeon_statistics";

    public void Configure(EntityTypeBuilder<HeroDungeonStatistic> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(statistic => new { statistic.GenerationId, statistic.HeroId });
        builder.Property(statistic => statistic.GenerationId).HasColumnName("generation_id");
        builder.Property(statistic => statistic.HeroId).HasColumnName("hero_id").HasMaxLength(128);
        builder
            .Property(statistic => statistic.DungeonsStarted)
            .HasColumnName(HeroCounterDefinition.DungeonsStarted)
            .HasDefaultValue(0L);
        builder
            .Property(statistic => statistic.GamesCompleted)
            .HasColumnName(HeroCounterDefinition.GamesCompleted)
            .HasDefaultValue(0L);
        builder
            .Property(statistic => statistic.DungeonsCompleted)
            .HasColumnName(HeroCounterDefinition.DungeonsCompleted)
            .HasDefaultValue(0L);
        builder
            .Property(statistic => statistic.BossesKilled)
            .HasColumnName(HeroCounterDefinition.BossesKilled)
            .HasDefaultValue(0L);
        builder
            .Property(statistic => statistic.SecondaryBossesKilled)
            .HasColumnName(HeroCounterDefinition.SecondaryBossesKilled)
            .HasDefaultValue(0L);
        builder
            .Property(statistic => statistic.RunsInParty)
            .HasColumnName(HeroCounterDefinition.RunsInParty)
            .HasDefaultValue(0L);
        builder
            .Property(statistic => statistic.RunsSolo)
            .HasColumnName(HeroCounterDefinition.RunsSolo)
            .HasDefaultValue(0L);
    }
}
