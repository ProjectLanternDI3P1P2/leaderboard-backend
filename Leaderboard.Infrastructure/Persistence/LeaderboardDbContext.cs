using Leaderboard.Domain.Entities;
using Leaderboard.Infrastructure.Persistence.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace Leaderboard.Infrastructure.Persistence;

public class LeaderboardDbContext(DbContextOptions<LeaderboardDbContext> options)
    : DbContext(options)
{
    public virtual DbSet<WarehouseRebuild> WarehouseRebuilds { get; set; }
    public virtual DbSet<WarehouseState> WarehouseState { get; set; }
    public virtual DbSet<PlayerStatistics> PlayerStatistics { get; set; }
    public virtual DbSet<PlayerActionStatistics> PlayerActionStatistics { get; set; }
    public virtual DbSet<HeroRanking> HeroRankings { get; set; }
    public virtual DbSet<RankingPeriod> RankingPeriods { get; set; }
    public virtual DbSet<HeroPeriodScore> HeroPeriodScores { get; set; }
    public virtual DbSet<CombatXpReceipt> CombatXpReceipts { get; set; }
    public virtual DbSet<CombatXpDecision> CombatXpDecisions { get; set; }
    public virtual DbSet<HeroXpAward> HeroXpAwards { get; set; }
    public virtual DbSet<HeroRankingSnapshot> HeroRankingSnapshots { get; set; }
    public virtual DbSet<ExcludedHero> ExcludedHeroes { get; set; }
    public virtual DbSet<HeroLobbyStatistic> HeroLobbyStatistics { get; set; }
    public virtual DbSet<HeroDungeonStatistic> HeroDungeonStatistics { get; set; }
    public virtual DbSet<HeroStatisticValue> HeroStatisticValues { get; set; }
    public virtual DbSet<WarehouseProcessedMessage> WarehouseProcessedMessages { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Applique toutes les configurations d'entités automatiquement
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LeaderboardDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
