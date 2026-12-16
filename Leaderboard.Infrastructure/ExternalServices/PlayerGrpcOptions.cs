namespace Leaderboard.Infrastructure.ExternalServices;

public sealed class PlayerGrpcOptions
{
    public const string SectionName = "Grpc:Player";
    public string Address { get; init; } = "http://player:8081";
    public int TimeoutSeconds { get; init; } = 5;
}
