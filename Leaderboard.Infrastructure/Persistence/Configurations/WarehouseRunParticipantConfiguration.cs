using Leaderboard.Infrastructure.Persistence.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leaderboard.Infrastructure.Persistence.Configurations;

public sealed class WarehouseRunParticipantConfiguration
    : IEntityTypeConfiguration<WarehouseRunParticipant>
{
    public void Configure(EntityTypeBuilder<WarehouseRunParticipant> builder)
    {
        builder.ToTable("warehouse_run_participants");
        builder.HasKey(fact => new
        {
            fact.GenerationId,
            fact.MessageId,
            fact.HeroId,
        });
        builder
            .HasIndex(fact => new
            {
                fact.GenerationId,
                fact.DungeonId,
                fact.GameSessionId,
            })
            .HasDatabaseName("ix_warehouse_run_participants_run");
        builder.Property(fact => fact.GenerationId).HasColumnName("generation_id");
        builder.Property(fact => fact.MessageId).HasColumnName("message_id");
        builder.Property(fact => fact.DungeonId).HasColumnName("dungeon_id");
        builder.Property(fact => fact.GameSessionId).HasColumnName("game_session_id");
        builder.Property(fact => fact.HeroId).HasColumnName("hero_id").HasMaxLength(128);
        builder.Property(fact => fact.Won).HasColumnName("won");
    }
}
