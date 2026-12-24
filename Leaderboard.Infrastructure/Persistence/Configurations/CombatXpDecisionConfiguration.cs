using Leaderboard.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leaderboard.Infrastructure.Persistence.Configurations;

public sealed class CombatXpDecisionConfiguration : IEntityTypeConfiguration<CombatXpDecision>
{
    public void Configure(EntityTypeBuilder<CombatXpDecision> builder)
    {
        builder.ToTable("combat_xp_decisions");
        builder.HasKey(x => new { x.CombatId, x.HeroId });
        builder.Property(x => x.CombatId).HasColumnName("combat_id").ValueGeneratedNever();
        builder.Property(x => x.HeroId).HasColumnName("hero_id");
        builder.Property(x => x.PlayerId).HasColumnName("player_id");
        builder.Property(x => x.CheckedAt).HasColumnName("checked_at");
        builder.Property(x => x.LeftAt).HasColumnName("left_at");
        builder.Property(x => x.Eligible).HasColumnName("eligible");
        builder.HasOne<CombatXpReceipt>().WithMany().HasForeignKey(x => x.CombatId);
        builder.HasIndex(x => x.HeroId);
    }
}
