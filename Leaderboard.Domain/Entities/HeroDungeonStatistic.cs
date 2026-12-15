namespace Leaderboard.Domain.Entities;

public sealed class HeroDungeonStatistic
{
    public Guid GenerationId { get; set; }
    public string HeroId { get; set; } = string.Empty;
    public long DungeonsStarted { get; set; }
}
