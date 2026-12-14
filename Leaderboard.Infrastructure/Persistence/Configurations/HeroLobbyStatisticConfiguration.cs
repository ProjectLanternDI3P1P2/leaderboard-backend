using Leaderboard.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leaderboard.Infrastructure.Persistence.Configurations;

public sealed class HeroLobbyStatisticConfiguration : IEntityTypeConfiguration<HeroLobbyStatistic>
{
    public const string TableName = "warehouse_hero_lobby_statistics";

    public void Configure(EntityTypeBuilder<HeroLobbyStatistic> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(statistic => new { statistic.GenerationId, statistic.HeroId });
        builder.Property(statistic => statistic.GenerationId).HasColumnName("generation_id");
        builder.Property(statistic => statistic.HeroId).HasColumnName("hero_id").HasMaxLength(128);
        builder.Property(statistic => statistic.LobbiesJoined).HasColumnName("lobbies_joined");
    }
}
