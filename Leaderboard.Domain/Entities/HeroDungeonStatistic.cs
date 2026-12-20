namespace Leaderboard.Domain.Entities;

public sealed class HeroDungeonStatistic
{
    public Guid GenerationId { get; set; }
    public string HeroId { get; set; } = string.Empty;
    public long DungeonsStarted { get; set; }
    public long GamesCompleted { get; set; }
    public long DungeonsCompleted { get; set; }
    public long BossesKilled { get; set; }
    public long SecondaryBossesKilled { get; set; }
    public long RunsInParty { get; set; }
    public long RunsSolo { get; set; }
}
