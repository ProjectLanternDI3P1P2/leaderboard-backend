using Leaderboard.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leaderboard.Infrastructure.Persistence.Configurations;

public sealed class HeroPeriodScoreConfiguration : IEntityTypeConfiguration<HeroPeriodScore>
{
    public void Configure(EntityTypeBuilder<HeroPeriodScore> builder)
    {
        builder.ToTable("hero_period_scores");
        builder.HasKey(score => new { score.PeriodId, score.HeroId });
        builder.Property(score => score.PeriodId).HasMaxLength(64);
        builder.Property(score => score.HeroId).HasMaxLength(128);
        builder.Property(score => score.HeroClass).HasMaxLength(32);
        builder.HasOne<RankingPeriod>().WithMany().HasForeignKey(score => score.PeriodId);
    }
}
