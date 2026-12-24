using Leaderboard.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leaderboard.Infrastructure.Persistence.Configurations;

public sealed class HeroXpAwardConfiguration : IEntityTypeConfiguration<HeroXpAward>
{
    public const string TableName = "hero_xp_awards";

    public void Configure(EntityTypeBuilder<HeroXpAward> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(award => award.Id);
        builder.Property(award => award.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(award => award.HeroId).HasColumnName("hero_id");
        builder.Property(award => award.PlayerId).HasColumnName("player_id");
        builder.Property(award => award.CombatId).HasColumnName("combat_id");
        builder.Property(award => award.PreviousLevel).HasColumnName("previous_level");
        builder.Property(award => award.NewLevel).HasColumnName("new_level");
        builder.Property(award => award.LevelUpId).HasColumnName("level_up_id");
        builder.Property(award => award.RunId).HasColumnName("run_id");
        builder.Property(award => award.SessionId).HasColumnName("session_id");
        builder.Property(award => award.SourceMessageId).HasColumnName("source_message_id");
        builder.Property(award => award.Amount).HasColumnName("amount");
        builder.Property(award => award.TotalXpAfter).HasColumnName("total_xp_after");
        builder.Property(award => award.OccurredAt).HasColumnName("occurred_at");
        builder.Property(award => award.CreditedAt).HasColumnName("credited_at");
        builder.Property(award => award.CurveVersion).HasColumnName("curve_version");
        builder.Property(award => award.PublishedAt).HasColumnName("published_at");
        builder.HasIndex(award => new
        {
            award.RunId,
            award.SessionId,
            award.HeroId,
        });
        builder.HasIndex(award => new { award.CombatId, award.HeroId }).IsUnique();
        builder.HasIndex(award => new { award.HeroId, award.TotalXpAfter });
        builder
            .HasIndex(award => award.Id)
            .HasDatabaseName("ix_hero_xp_awards_pending")
            .HasFilter("published_at IS NULL");
    }
}
