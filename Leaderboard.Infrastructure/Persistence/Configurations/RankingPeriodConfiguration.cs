using Leaderboard.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leaderboard.Infrastructure.Persistence.Configurations;

public sealed class RankingPeriodConfiguration : IEntityTypeConfiguration<RankingPeriod>
{
    public void Configure(EntityTypeBuilder<RankingPeriod> builder)
    {
        builder.ToTable("ranking_periods");
        builder.HasKey(period => period.Id);
        builder.Property(period => period.Id).HasMaxLength(64);
        builder.Property(period => period.Kind).HasMaxLength(16);
        builder.Property(period => period.Label).HasMaxLength(64);
        builder.HasIndex(period => new { period.Kind, period.StartsAt }).IsUnique();
    }
}
