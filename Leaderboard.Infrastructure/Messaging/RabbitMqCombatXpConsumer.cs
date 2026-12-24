using Google.Protobuf;
using Leaderboard.Domain.Services;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Progression.Combat.V1;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Reward.Contracts.Events.V1;

namespace Leaderboard.Infrastructure.Messaging;

/// <summary>Consumes Reward's persisted combat result independently of raw event collection.</summary>
public sealed class RabbitMqCombatXpConsumer(
    IServiceScopeFactory scopes,
    IOptions<RabbitMqOptions> options,
    IClock clock,
    ILogger<RabbitMqCombatXpConsumer> logger
) : BackgroundService
{
    private const string RoutingKey = "rewards.combat-xp.v1";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Combat XP consumer stopped, reconnecting");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ConsumeAsync(CancellationToken token)
    {
        var settings = options.Value;
        var factory = new ConnectionFactory
        {
            HostName = settings.HostName,
            Port = settings.Port,
            VirtualHost = settings.VirtualHost,
            UserName = settings.UserName,
            Password = settings.Password,
            AutomaticRecoveryEnabled = false,
        };
        await using var connection = await factory.CreateConnectionAsync(token);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: token);
        await channel.BasicQosAsync(0, 1, false, token);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var consumer = new AsyncEventingBasicConsumer(channel);
        channel.ChannelShutdownAsync += (_, _) =>
        {
            stopped.TrySetException(new IOException("Combat XP channel closed."));
            return Task.CompletedTask;
        };
        consumer.UnregisteredAsync += (_, _) =>
        {
            stopped.TrySetException(new IOException("Combat XP subscription cancelled."));
            return Task.CompletedTask;
        };
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                var receivedAt = clock.UtcNow;
                if (
                    delivery.RoutingKey == "dungeon.combat-resolved.v1"
                    && settings.ConsumeCombatAcceptances
                )
                {
                    if (await AcceptAsync(delivery, token))
                        await channel.BasicAckAsync(delivery.DeliveryTag, false, token);
                    else
                        await channel.BasicRejectAsync(delivery.DeliveryTag, false, token);
                    return;
                }
                CombatXp? reward = settings.ConsumeCombatXp ? Decode(delivery) : null;
                if (reward is null)
                {
                    logger.LogWarning(
                        "Rejected malformed combat XP message {Id}",
                        delivery.BasicProperties.MessageId
                    );
                    await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, token);
                    return;
                }
                await using var scope = scopes.CreateAsyncScope();
                var player = scope.ServiceProvider.GetRequiredService<PlayerHeroProfilesClient>();
                var ledger = scope.ServiceProvider.GetRequiredService<CombatXpLedger>();
                Dictionary<Guid, DateTimeOffset> departures = await ledger.NeedsLookupAsync(
                    reward,
                    token
                )
                    ? await player.ReadDeparturesAsync(
                        Guid.Parse(reward.Combat.GameSessionId),
                        Guid.Parse(reward.Combat.RunId),
                        token
                    )
                    : [];
                await ledger.CreditAsync(reward, departures, receivedAt, token);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, token);
            }
            catch (Exception exception)
            {
                // A failed lookup or commit must not grant an unverified award. Closing the
                // channel returns the unacknowledged delivery to the broker for retry.
                stopped.TrySetException(exception);
            }
        };
        if (settings.ConsumeCombatXp)
            await channel.BasicConsumeAsync(settings.CombatXpQueueName, false, consumer, token);
        if (settings.ConsumeCombatAcceptances)
            await channel.BasicConsumeAsync(settings.AcceptanceQueueName, false, consumer, token);
        await stopped.Task.WaitAsync(token);
    }

    private async Task<bool> AcceptAsync(BasicDeliverEventArgs delivery, CancellationToken token)
    {
        CombatResolved combat;
        try
        {
            combat = CombatResolved.Parser.ParseFrom(delivery.Body.Span);
            if (
                combat.MessageId != delivery.BasicProperties.MessageId
                || !ValidId(combat.MessageId)
                || !ValidId(combat.CombatId)
                || !ValidId(combat.RunId)
                || !ValidId(combat.GameSessionId)
                || combat.Floor is < 1 or > 4
                || !combat.HasWon
                || combat.Participants.Count is < 1 or > 4
                || combat.Participants.Any(a => !ValidId(a.HeroId) || !ValidId(a.PlayerId))
                || combat.Participants.DistinctBy(a => a.HeroId).Count()
                    != combat.Participants.Count
                || combat.OccurredAt == null
            )
                return false;
            _ = (combat.CombatEndedAt ?? combat.OccurredAt).ToDateTimeOffset();
        }
        catch (Exception e) when (e is InvalidProtocolBufferException or InvalidOperationException)
        {
            return false;
        }
        if (combat.IsSimulated)
            return true;
        await using var scope = scopes.CreateAsyncScope();
        var ledger = scope.ServiceProvider.GetRequiredService<CombatAcceptanceLedger>();
        if (await ledger.IsRecordedAsync(Guid.Parse(combat.CombatId), token))
            return true;
        var player = scope.ServiceProvider.GetRequiredService<PlayerHeroProfilesClient>();
        var departures = await player.ReadDeparturesAsync(
            Guid.Parse(combat.GameSessionId),
            Guid.Parse(combat.RunId),
            token
        );
        await ledger.RecordAsync(combat, departures, clock.UtcNow, token);
        return true;
    }

    private static CombatXp? Decode(BasicDeliverEventArgs delivery)
    {
        if (delivery.RoutingKey != RoutingKey)
            return null;
        try
        {
            var reward = CombatXp.Parser.ParseFrom(delivery.Body.Span);
            return
                reward.MessageId == delivery.BasicProperties.MessageId
                && ValidId(reward.MessageId)
                && reward.Amount > 0
                && reward.FormulaVersion > 0
                && ValidCombat(reward.Combat)
                ? reward
                : null;
        }
        catch (InvalidProtocolBufferException)
        {
            return null;
        }
    }

    private static bool ValidId(string value) =>
        Guid.TryParseExact(value, "D", out Guid id)
        && id != Guid.Empty
        && id.ToString("D") == value;

    private static bool ValidCombat(RewardedCombat? combat)
    {
        if (
            combat
            is not {
                Won: true,
                Floor: >= 1 and <= 4,
                DungeonLevel: > 0,
                OccurredAt: not null,
                PartySize: >= 0 and <= 4,
                Participants.Count: > 0 and <= 4
            }
        )
            return false;
        try
        {
            _ = combat.OccurredAt.ToDateTimeOffset();
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        HashSet<string> heroes = new(StringComparer.Ordinal);
        return (combat.PartySize == 0 || combat.PartySize >= combat.Participants.Count)
            && ValidId(combat.MessageId)
            && ValidId(combat.CombatId)
            && ValidId(combat.RunId)
            && ValidId(combat.GameSessionId)
            && combat.Participants.All(p =>
                ValidId(p.HeroId) && ValidId(p.PlayerId) && heroes.Add(p.HeroId)
            );
    }
}
