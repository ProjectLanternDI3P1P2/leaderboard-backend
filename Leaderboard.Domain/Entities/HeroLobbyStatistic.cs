namespace Leaderboard.Domain.Entities;

public sealed class HeroLobbyStatistic
{
    public Guid GenerationId { get; set; }
    public string HeroId { get; set; } = string.Empty;
    public long LobbiesJoined { get; set; }
}
