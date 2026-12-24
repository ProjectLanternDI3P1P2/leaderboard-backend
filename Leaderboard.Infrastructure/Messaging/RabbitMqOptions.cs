namespace Leaderboard.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";
    public bool Enabled { get; init; }
    public bool PublishXpAwards { get; init; }
    public bool ConsumeCombatAcceptances { get; init; }
    public string AcceptanceQueueName { get; init; } = "leaderboard.dungeon-acceptance";
    public bool ConsumeCombatXp { get; init; }
    public string CombatXpQueueName { get; init; } = "leaderboard.combat-xp";
    public string HostName { get; init; } = "localhost";
    public int Port { get; init; } = 5672;
    public string VirtualHost { get; init; } = "/";
    public string UserName { get; init; } = "guest";
    public string Password { get; init; } = string.Empty;
    public string ExchangeName { get; init; } = "leaderboard.events";
}
