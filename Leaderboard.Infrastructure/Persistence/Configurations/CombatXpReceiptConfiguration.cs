using Leaderboard.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leaderboard.Infrastructure.Persistence.Configurations;

public sealed class CombatXpReceiptConfiguration : IEntityTypeConfiguration<CombatXpReceipt>
{
    public void Configure(EntityTypeBuilder<CombatXpReceipt> builder)
    {
        builder.ToTable("combat_xp_receipts");
        builder.HasKey(x => x.CombatId);
        builder.Property(x => x.CombatId).HasColumnName("combat_id").ValueGeneratedNever();
        builder.Property(x => x.SourceMessageId).HasColumnName("source_message_id");
        builder.Property(x => x.DungeonMessageId).HasColumnName("dungeon_message_id");
        builder.Property(x => x.RunId).HasColumnName("run_id");
        builder.Property(x => x.SessionId).HasColumnName("session_id");
        builder.Property(x => x.DungeonLevel).HasColumnName("dungeon_level");
        builder.Property(x => x.Floor).HasColumnName("floor");
        builder.Property(x => x.PartySize).HasColumnName("party_size");
        builder.Property(x => x.FormulaVersion).HasColumnName("formula_version");
        builder.Property(x => x.SchemaVersion).HasColumnName("schema_version");
        builder.Property(x => x.Amount).HasColumnName("amount");
        builder.Property(x => x.OccurredAt).HasColumnName("occurred_at");
        builder.Property(x => x.ReceivedAt).HasColumnName("received_at");
        builder.HasIndex(x => x.SourceMessageId).IsUnique();
        builder.HasIndex(x => new { x.RunId, x.SessionId });
    }
}
