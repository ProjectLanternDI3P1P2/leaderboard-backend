namespace Leaderboard.Domain.Entities;

public sealed class HeroPeriodScore
{
    public string PeriodId { get; set; } = string.Empty;
    public string HeroId { get; set; } = string.Empty;
    public string HeroClass { get; set; } = string.Empty;
    public long Xp { get; set; }
    public int Level { get; set; }
    public int Runs { get; set; }
    public double WinRate { get; set; }
    public DateTimeOffset? LastActivityAt { get; set; }
}
