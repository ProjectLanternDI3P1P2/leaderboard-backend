using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Services;
using Leaderboard.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Leaderboard.Infrastructure.Messaging;

/// <summary>Publishes the committed XP ledger with stable IDs and broker confirmations.</summary>
public sealed class RabbitMqXpAwardPublisher(
    IServiceScopeFactory scopes,
    IOptions<RabbitMqOptions> options,
    IClock clock,
    ILogger<RabbitMqXpAwardPublisher> logger
) : BackgroundService
{
    private const string Exchange = "progression.events";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await PublishBatchAsync(stoppingToken))
                    continue;

                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Could not publish persisted XP awards; retrying");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task<bool> PublishBatchAsync(CancellationToken stoppingToken)
    {
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(
            stoppingToken
        );
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        CancellationToken cancellationToken = deadline.Token;

        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<LeaderboardDbContext>();
        await using var transaction = await database.Database.BeginTransactionAsync(
            cancellationToken
        );
        List<HeroXpAward> awards = await database
            .HeroXpAwards.FromSqlRaw(
                """
                SELECT * FROM hero_xp_awards
                WHERE published_at IS NULL AND combat_id IS NOT NULL
                ORDER BY id
                LIMIT 25
                FOR UPDATE SKIP LOCKED
                """
            )
            .ToListAsync(cancellationToken);
        if (awards.Count == 0)
            return false;

        RabbitMqOptions broker = options.Value;
        var factory = new ConnectionFactory
        {
            HostName = broker.HostName,
            Port = broker.Port,
            VirtualHost = broker.VirtualHost,
            UserName = broker.UserName,
            Password = broker.Password,
            AutomaticRecoveryEnabled = false,
        };
        await using IConnection connection = await factory.CreateConnectionAsync(cancellationToken);
        await using IChannel channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true
            ),
            cancellationToken
        );

        foreach (HeroXpAward award in awards)
        {
            foreach (GameEventEnvelope envelope in CreateEvents(award))
                await channel.BasicPublishAsync(
                    Exchange,
                    envelope.EventType + ".v1",
                    mandatory: true,
                    new BasicProperties
                    {
                        MessageId = envelope.MessageId,
                        CorrelationId = envelope.CorrelationId,
                        ContentType = "application/x-protobuf",
                        Persistent = true,
                    },
                    envelope.ToByteArray(),
                    cancellationToken
                );
            award.PublishedAt = clock.UtcNow;
        }

        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static IEnumerable<GameEventEnvelope> CreateEvents(HeroXpAward award)
    {
        Guid combatId = award.CombatId!.Value;
        GameEventEnvelope Envelope(Guid id, string type) =>
            new()
            {
                EnvelopeVersion = 1,
                MessageId = id.ToString("D"),
                TransactionId = combatId.ToString("D"),
                ProducerSquad = ProducerSquad.Progression,
                EventType = type,
                EventVersion = 1,
                OccurredAt = Timestamp.FromDateTimeOffset(award.OccurredAt),
                CorrelationId = award.SessionId.ToString("D"),
                CausationId = award.SourceMessageId.ToString("D"),
            };
        var actor = new Actor
        {
            HeroId = award.HeroId.ToString("D"),
            PlayerId = award.PlayerId.ToString("D"),
        };
        var xp = Envelope(award.Id, "progression.xp-awarded");
        xp.XpAwarded = new XpAwarded
        {
            XpAwardId = xp.MessageId,
            Actor = actor,
            Amount = (ulong)award.Amount,
            TotalXpAfter = (ulong)award.TotalXpAfter,
            Source = new RewardSource
            {
                Type = RewardSourceType.Combat,
                SourceId = combatId.ToString("D"),
            },
        };
        yield return xp;

        if (award.LevelUpId is not Guid levelUpId)
            yield break;
        var level = Envelope(levelUpId, "progression.level-up");
        level.LevelUp = new LevelUp
        {
            Actor = actor,
            PreviousLevel = (uint)award.PreviousLevel!.Value,
            NewLevel = (uint)award.NewLevel!.Value,
            XpAwardId = xp.MessageId,
        };
        if (award.CurveVersion is int version)
            level.LevelUp.CurveVersion = checked((uint)version);
        yield return level;
    }
}
