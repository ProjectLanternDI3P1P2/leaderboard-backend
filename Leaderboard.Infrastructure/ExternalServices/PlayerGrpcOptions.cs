namespace Leaderboard.Infrastructure.ExternalServices;

public sealed class PlayerGrpcOptions
{
    public const string SectionName = "Grpc:Player";
    public Uri? Address { get; init; }
    public int TimeoutSeconds { get; init; } = 5;
}
