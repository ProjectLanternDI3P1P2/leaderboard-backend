using Leaderboard.Contracts.Collection.V1;

namespace Leaderboard.Infrastructure.Messaging;

public sealed class RawEventConsumerOptions
{
    public const string SectionName = "RawEventConsumer";

    private static readonly IReadOnlyList<string> DefaultSourceExchanges = GameEventContract
        .Events.Select(e => e.EventType.Split('.')[0] + ".events")
        .Distinct()
        .ToArray();

    public bool Enabled { get; init; }
    public string QueueName { get; init; } = "leaderboard.raw-events";
    public string DeadLetterQueueName { get; init; } = "leaderboard.raw-events.dead";
    public string BindingKey { get; init; } = "#";

    /// <summary>
    /// Bind only to <c>RabbitMq:ExchangeName</c> when the platform routes events
    /// from producer exchanges to that exchange.
    /// </summary>
    public bool UseBrokerExchangeOnly { get; init; }

    /// <summary>
    /// Direct exchanges to bind. When omitted, use the five exchanges from the event catalogue.
    /// An empty list uses <c>RabbitMq:ExchangeName</c>.
    /// </summary>
    public List<string>? SourceExchanges { get; init; }

    public int BatchSize { get; init; } = 100;
    public TimeSpan BatchTimeout { get; init; } = TimeSpan.FromMilliseconds(500);
    public int MaxAttempts { get; init; } = 5;
    public TimeSpan InitialBackoff { get; init; } = TimeSpan.FromMilliseconds(500);
    public TimeSpan ReconnectDelay { get; init; } = TimeSpan.FromSeconds(5);

    internal IReadOnlyList<string> GetSourceExchanges(string brokerExchangeName) =>
        UseBrokerExchangeOnly || SourceExchanges is { Count: 0 }
            ? [brokerExchangeName]
            : SourceExchanges ?? DefaultSourceExchanges;
}
