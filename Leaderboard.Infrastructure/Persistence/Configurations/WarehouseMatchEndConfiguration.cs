using Leaderboard.Infrastructure.Persistence.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leaderboard.Infrastructure.Persistence.Configurations;

public class WarehouseMatchEndConfiguration : IEntityTypeConfiguration<WarehouseMatchEnd>
{
    public const string TableName = "warehouse_match_ends";

    public void Configure(EntityTypeBuilder<WarehouseMatchEnd> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(message => message.MessageId);
        builder
            .Property(message => message.MessageId)
            .HasColumnName("message_id")
            .ValueGeneratedNever();
        builder.Property(message => message.ReceivedAt).HasColumnName("received_at");
    }
}
