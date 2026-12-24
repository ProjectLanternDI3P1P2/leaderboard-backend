using Google.Protobuf;
using Leaderboard.Application.Ports;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.ValueObjects;

namespace Leaderboard.Infrastructure.Warehouse;

/// <summary>Projects a contract event into player actions, retaining the heroes in run and combat results.</summary>
public sealed class GameEventPlayerActionDecoder : IPlayerActionDecoder
{
    public IReadOnlyList<PlayerAction> Decode(RawEvent rawEvent)
    {
        if (rawEvent.ParseStatus != "Valid")
            return [];

        GameEventEnvelope message;
        try
        {
            message = GameEventEnvelope.Parser.ParseFrom(rawEvent.Payload);
        }
        catch (InvalidProtocolBufferException)
        {
            return [];
        }
        if (GameEventContract.Validate(message).Count != 0)
            return [];

        var context = message.TypedContext is { } typed
            ? CollectionRecords.WriteContext(typed)
            : message.ContextRecord?.RecordJson;
        if (context is not null)
        {
            var id = Guid.Parse(message.MessageId);
            var occurred = message.OccurredAt.ToDateTimeOffset();
            return
            [
                new PlayerAction(id, string.Empty, message.EventType, 0m, occurred)
                {
                    ContextFact = new ContextFact(
                        id,
                        Guid.Parse(message.TransactionId),
                        occurred,
                        rawEvent.ReceivedAt,
                        message.EventType,
                        context
                    ),
                },
            ];
        }

        if (message.TypedEvidence is not null || message.EvidenceBatch is not null)
        {
            var batch = message.TypedEvidence;
            var legacy = message.EvidenceBatch;
            var records = batch is null
                ? System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement[]>(
                    legacy.RecordsJson
                )
                : batch
                    .Records.Select(row =>
                        System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(
                            CollectionRecords.WriteEvidence(row)
                        )
                    )
                    .ToArray();
            return
            [
                new PlayerAction(
                    Guid.Parse(message.MessageId),
                    batch?.PlayerId ?? legacy.PlayerId,
                    message.EventType,
                    0m,
                    message.OccurredAt.ToDateTimeOffset()
                )
                {
                    HeroId = batch?.HeroId ?? legacy.HeroId,
                    IsEvidenceBatch = true,
                    EvidenceJson = System.Text.Json.JsonSerializer.Serialize(
                        new
                        {
                            run_id = batch is null ? legacy.RunId
                            : batch.HasRunId ? batch.RunId
                            : null,
                            combat_id = batch is null
                                ? legacy.HasCombatId
                                    ? legacy.CombatId
                                    : null
                                : batch.HasCombatId
                                    ? batch.CombatId
                                    : null,
                            records,
                        }
                    ),
                    Context = new ActionContext(
                        rawEvent.ReceivedAt,
                        Guid.Parse(message.TransactionId),
                        1,
                        "batch",
                        null,
                        null,
                        null,
                        null,
                        null
                    ),
                },
            ];
        }
        // Keep simulated bodies in the raw archive. They are never competitive facts.
        if (
            message.CombatCompleted?.IsSimulated == true
            || message.DungeonRunEnded?.IsSimulated == true
        )
            return [];
        return DecodeActions(message, rawEvent);
    }

    private static IReadOnlyList<PlayerAction> DecodeActions(
        GameEventEnvelope message,
        RawEvent rawEvent
    )
    {
        IEnumerable<Actor> actors = message.PayloadCase switch
        {
            GameEventEnvelope.PayloadOneofCase.DungeonRunStarted => message
                .DungeonRunStarted
                .Participants,
            GameEventEnvelope.PayloadOneofCase.FloorEntered => message.FloorEntered.Participants,
            GameEventEnvelope.PayloadOneofCase.DungeonRunEnded => message
                .DungeonRunEnded
                .Participants,
            GameEventEnvelope.PayloadOneofCase.CombatStarted => message.CombatStarted.Participants,
            GameEventEnvelope.PayloadOneofCase.CombatEnded => message.CombatEnded.Participants,
            GameEventEnvelope.PayloadOneofCase.CombatCompleted => message
                .CombatCompleted
                .Result
                .Participants,
            GameEventEnvelope.PayloadOneofCase.SkillUsed => [message.SkillUsed.Actor],
            GameEventEnvelope.PayloadOneofCase.ConsumableUsed => [message.ConsumableUsed.Actor],
            GameEventEnvelope.PayloadOneofCase.DungeonProgressRecorded =>
            [
                new Actor
                {
                    HeroId = message.DungeonProgressRecorded.HeroId,
                    PlayerId = message.DungeonProgressRecorded.PlayerId,
                },
            ],
            GameEventEnvelope.PayloadOneofCase.HeroCreated => [message.HeroCreated.Actor],
            GameEventEnvelope.PayloadOneofCase.ParticipantJoined =>
            [
                message.ParticipantJoined.Actor,
            ],
            GameEventEnvelope.PayloadOneofCase.ParticipantLeft => [message.ParticipantLeft.Actor],
            GameEventEnvelope.PayloadOneofCase.ItemGranted => [message.ItemGranted.Actor],
            GameEventEnvelope.PayloadOneofCase.ItemEquipped => [message.ItemEquipped.Actor],
            GameEventEnvelope.PayloadOneofCase.GoldEarned => [message.GoldEarned.Actor],
            GameEventEnvelope.PayloadOneofCase.XpAwarded => [message.XpAwarded.Actor],
            GameEventEnvelope.PayloadOneofCase.LevelUp => [message.LevelUp.Actor],
            _ => [],
        };
        decimal value = message.PayloadCase switch
        {
            GameEventEnvelope.PayloadOneofCase.SkillUsed => message.SkillUsed.ManaSpent,
            GameEventEnvelope.PayloadOneofCase.ConsumableUsed => message.ConsumableUsed.Quantity,
            GameEventEnvelope.PayloadOneofCase.ItemGranted => message.ItemGranted.Quantity,
            GameEventEnvelope.PayloadOneofCase.GoldEarned => message.GoldEarned.Amount,
            GameEventEnvelope.PayloadOneofCase.XpAwarded => message.XpAwarded.Amount,
            GameEventEnvelope.PayloadOneofCase.LevelUp => message.LevelUp.NewLevel
                - message.LevelUp.PreviousLevel,
            _ => 0m,
        };
        string unit = message.PayloadCase switch
        {
            GameEventEnvelope.PayloadOneofCase.SkillUsed => "mana",
            GameEventEnvelope.PayloadOneofCase.ConsumableUsed
            or GameEventEnvelope.PayloadOneofCase.ItemGranted => "items",
            GameEventEnvelope.PayloadOneofCase.GoldEarned => "gold",
            GameEventEnvelope.PayloadOneofCase.XpAwarded => "xp",
            GameEventEnvelope.PayloadOneofCase.LevelUp => "levels",
            _ => "event",
        };
        var session = message.ParticipantJoined?.GameSessionId
            ?? message.ParticipantLeft?.GameSessionId
            ?? message.DungeonRunStarted?.GameSessionId
            ?? message.DungeonRunEnded?.GameSessionId;
        var award = message.XpAwarded?.XpAwardId ?? message.LevelUp?.XpAwardId;
        // Preserve the typed business payload without transport metadata. SQL projections
        // can add dimensions later without replaying the raw archive.
        var payloadField = GameEventEnvelope.Descriptor.FindFieldByNumber((int)message.PayloadCase);
        var evidenceJson = JsonFormatter.Default.Format(
            (IMessage)payloadField.Accessor.GetValue(message)
        );
        var context = new ActionContext(
            rawEvent.ReceivedAt,
            Guid.Parse(message.TransactionId),
            checked((int)message.EventVersion),
            unit,
            session is null ? null : Guid.Parse(session),
            message.ParticipantJoined?.IsCreator,
            (int?)message.ParticipantLeft?.Reason,
            message.DungeonRunStarted?.InitialFloorNumber,
            award is null ? null : Guid.Parse(award)
        );
        // Preserve each hero even if several belong to one player. Player totals
        // still count one action per player in the aggregator.
        if (
            message.DungeonRunStarted is null
            && message.DungeonRunEnded is null
            && message.CombatCompleted is null
        )
            actors = actors.DistinctBy(actor => actor.PlayerId);

        // Only a completion confirms Dungeon accepted the result. CombatEnded
        // carries the same monsters under a separate message ID.
        int partySize = message.DungeonRunStarted?.Participants.Count ?? 0;
        int bosses = CountDefeated(message.CombatCompleted, MonsterRank.Boss);
        int secondaryBosses = CountDefeated(message.CombatCompleted, MonsterRank.MiniBoss);
        Guid messageId = Guid.Parse(message.MessageId);
        return actors
            .Select(actor => new PlayerAction(
                messageId,
                actor.PlayerId,
                message.EventType,
                value,
                message.OccurredAt.ToDateTimeOffset()
            )
            {
                Context = context,
                EvidenceJson = evidenceJson,
                IsBaseline = message.DungeonProgressRecorded?.Reason == "baseline",
                HeroId = actor.HeroId,
                BossesKilled = bosses,
                SecondaryBossesKilled = secondaryBosses,
                PartySize = partySize,
                Participation = message switch
                {
                    { DungeonRunStarted: { } start } => new RunParticipation(
                        messageId,
                        Guid.Parse(start.DungeonId),
                        Guid.Parse(start.GameSessionId),
                        actor.HeroId,
                        null
                    ),
                    { DungeonRunEnded: { } end } => new RunParticipation(
                        messageId,
                        Guid.Parse(end.DungeonId),
                        Guid.Parse(end.GameSessionId),
                        actor.HeroId,
                        end.Outcome == RunOutcome.Won,
                        message.OccurredAt.ToDateTimeOffset(),
                        end.FinalFloorNumber,
                        end.Outcome == RunOutcome.Abandoned
                    ),
                    _ => null,
                },
            })
            .ToArray();
    }

    private static int CountDefeated(CombatCompleted? completed, MonsterRank rank) =>
        completed?.Result.MonsterResults.Count(result =>
            result.Outcome == MonsterOutcome.Defeated && result.Monster.Rank == rank
        ) ?? 0;
}
