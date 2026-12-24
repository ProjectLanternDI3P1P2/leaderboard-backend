using Leaderboard.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Leaderboard.Infrastructure.Messaging;

public static class MessagingServiceRegistration
{
    public static IServiceCollection AddMessaging(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        RabbitMqOptions options = configuration
            .GetSection(RabbitMqOptions.SectionName)
            .Get<RabbitMqOptions>()
            ?? new RabbitMqOptions();
        Validate(options);
        services.AddSingleton(Options.Create(options));

        RawEventConsumerOptions consumerOptions = configuration
            .GetSection(RawEventConsumerOptions.SectionName)
            .Get<RawEventConsumerOptions>()
            ?? new RawEventConsumerOptions();
        ValidateConsumer(options, consumerOptions);
        services.AddSingleton(Options.Create(consumerOptions));
        if (consumerOptions.Enabled)
        {
            services
                .AddSingleton<RawEventBatchWriter>()
                .AddSingleton<RawEventBatchProcessor>()
                .AddHostedService<RabbitMqRawEventConsumer>();
        }

        if (options.ConsumeCombatXp || options.ConsumeCombatAcceptances)
            services
                .AddScoped<CombatAcceptanceLedger>()
                .AddScoped<CombatXpLedger>()
                .AddHostedService<RabbitMqCombatXpConsumer>();
        if (options.PublishXpAwards)
            services.AddHostedService<RabbitMqXpAwardPublisher>();

        return services;
    }

    private static void Validate(RabbitMqOptions options)
    {
        if (
            options.ConsumeCombatXp
            && (!options.PublishXpAwards || string.IsNullOrWhiteSpace(options.CombatXpQueueName))
        )
            throw new InvalidOperationException(
                "Combat XP consumption requires the XP publisher and a queue."
            );
        if (
            options.ConsumeCombatAcceptances
            && (!options.Enabled || string.IsNullOrWhiteSpace(options.AcceptanceQueueName))
        )
            throw new InvalidOperationException("Combat acceptance requires RabbitMQ and a queue.");
        if (options.PublishXpAwards && !options.Enabled)
            throw new InvalidOperationException(
                "RabbitMq:PublishXpAwards requires RabbitMq:Enabled."
            );

        if (options.Enabled && string.IsNullOrWhiteSpace(options.Password))
        {
            throw new InvalidOperationException("RabbitMq:Password is required when enabled.");
        }

        if (options.Port is < 1 or > 65535)
        {
            throw new InvalidOperationException("RabbitMq:Port must be between 1 and 65535.");
        }

        if (
            string.IsNullOrWhiteSpace(options.HostName)
            || string.IsNullOrWhiteSpace(options.ExchangeName)
            || string.IsNullOrWhiteSpace(options.VirtualHost)
            || string.IsNullOrWhiteSpace(options.UserName)
        )
        {
            throw new InvalidOperationException(
                "RabbitMq:HostName and RabbitMq:ExchangeName are required."
            );
        }
    }

    private static void ValidateConsumer(RabbitMqOptions rabbitMq, RawEventConsumerOptions options)
    {
        if (!options.Enabled)
        {
            return;
        }

        if (!rabbitMq.Enabled)
        {
            throw new InvalidOperationException(
                "RawEventConsumer:Enabled requires RabbitMq:Enabled."
            );
        }

        if (
            options.BatchSize is < 1 or > ushort.MaxValue
            || options.MaxAttempts < 1
            || string.IsNullOrWhiteSpace(options.QueueName)
            || options.BatchTimeout <= TimeSpan.Zero
            || options.InitialBackoff < TimeSpan.Zero
            || options.ReconnectDelay <= TimeSpan.Zero
            || (
                !options.TopologyProvisioned
                && (
                    string.IsNullOrWhiteSpace(options.DeadLetterQueueName)
                    || options.QueueName == options.DeadLetterQueueName
                    || string.IsNullOrWhiteSpace(options.BindingKey)
                    || options.SourceExchanges?.Any(string.IsNullOrWhiteSpace) == true
                )
            )
        )
        {
            throw new InvalidOperationException(
                "RawEventConsumer: BatchSize, MaxAttempts and the queue names must be valid."
            );
        }
    }
}
