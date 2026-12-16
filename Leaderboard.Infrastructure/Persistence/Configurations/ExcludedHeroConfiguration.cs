using Leaderboard.Infrastructure.Persistence.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leaderboard.Infrastructure.Persistence.Configurations;

public sealed class ExcludedHeroConfiguration : IEntityTypeConfiguration<ExcludedHero>
{
    public const string TableName = "warehouse_excluded_heroes";

    public void Configure(EntityTypeBuilder<ExcludedHero> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(hero => hero.HeroId);
        builder.Property(hero => hero.HeroId).HasColumnName("hero_id").HasMaxLength(128);
    }
}
