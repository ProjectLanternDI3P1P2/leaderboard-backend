using System.Data.Common;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Repositories;
using Leaderboard.Domain.ValueObjects;
using Leaderboard.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace Leaderboard.Infrastructure.Persistence.Warehouse;

/// <summary>
/// Writes each batch with set-based statements, keeping round trips independent of batch size.
/// </summary>
public sealed class PostgresWarehouseBatch(
    LeaderboardDbContext dbContext,
    IDbContextTransaction transaction,
    Guid generationId,
    bool incremental = false
) : IWarehouseBatch
{
    private const string RegisterSql = $"""
        INSERT INTO {WarehouseProcessedMessageConfiguration.TableName} (generation_id, message_id)
        SELECT @generation_id, unnest(@message_ids)
        ON CONFLICT DO NOTHING
        RETURNING message_id
        """;

    private const string RegisterIncrementSql = """
        INSERT INTO warehouse_processed_messages (generation_id, message_id)
        SELECT @generation_id, input.id FROM unnest(@message_ids) AS input(id)
        WHERE NOT EXISTS (
            SELECT 1 FROM warehouse_processed_messages applied
            WHERE applied.generation_id = (SELECT history_generation_id FROM warehouse_state)
                AND applied.message_id = input.id
        )
        ON CONFLICT DO NOTHING
        RETURNING message_id
        """;

    private const string ApplyPlayersSql = $"""
        INSERT INTO {PlayerStatisticsConfiguration.TableName} AS s
            (generation_id, player_id, total_actions, last_action_at)
        SELECT @generation_id, d.player_id, d.total_actions, d.last_action_at
        FROM unnest(@player_ids, @total_actions, @last_action_ats)
            AS d(player_id, total_actions, last_action_at)
        ON CONFLICT (generation_id, player_id) DO UPDATE SET
            total_actions = s.total_actions + excluded.total_actions,
            last_action_at = GREATEST(s.last_action_at, excluded.last_action_at)
        """;

    private const string ApplyActionsSql = $"""
        INSERT INTO {PlayerActionStatisticsConfiguration.TableName} AS s
            (generation_id, player_id, action_type, action_count, value_total)
        SELECT @generation_id, d.player_id, d.action_type, d.action_count, d.value_total
        FROM unnest(@player_ids, @action_types, @action_counts, @value_totals)
            AS d(player_id, action_type, action_count, value_total)
        ON CONFLICT (generation_id, player_id, action_type) DO UPDATE SET
            action_count = s.action_count + excluded.action_count,
            value_total = s.value_total + excluded.value_total
        """;

    private const string GenerationIdParameter = "generation_id";

    private const string ApplyHeroesSql = $"""
        INSERT INTO {HeroRankingSnapshotConfiguration.TableName} AS s
            (generation_id, hero_id, player_id, hero_class_id, total_xp, level, first_seen_at, last_activity_at)
        SELECT @generation_id, d.hero_id, d.player_id, d.hero_class_id,
            coalesce(d.total_xp, 0), coalesce(d.level, 1), d.first_seen_at, d.last_activity_at
        FROM unnest(@hero_ids, @hero_player_ids, @hero_class_ids, @hero_total_xps,
            @hero_levels, @first_seen_ats, @hero_last_activity_ats)
            AS d(hero_id, player_id, hero_class_id, total_xp, level, first_seen_at, last_activity_at)
        WHERE NOT EXISTS (SELECT 1 FROM {ExcludedHeroConfiguration.TableName} x WHERE x.hero_id = d.hero_id)
        ON CONFLICT (generation_id, hero_id) DO UPDATE SET
            player_id = excluded.player_id,
            hero_class_id = coalesce(excluded.hero_class_id, s.hero_class_id),
            total_xp = greatest(s.total_xp, excluded.total_xp),
            level = greatest(s.level, excluded.level),
            first_seen_at = least(s.first_seen_at, excluded.first_seen_at),
            last_activity_at = greatest(s.last_activity_at, excluded.last_activity_at)
        """;

    public async Task ApplyAccountDeletionsAsync(
        IReadOnlyCollection<RawEvent> receipts,
        CancellationToken cancellationToken
    )
    {
        var deletions = receipts.Select(AccountErasure.Read).OfType<AccountErasure>().ToArray();
        if (deletions.Length == 0)
            return;

        // Register these receipts for the scheduler, without adding a player action.
        // A replay must restore the erasure marker even when there is no account yet.
        await RegisterMessagesAsync(
            [.. deletions.Select(d => d.Receipt.MessageId!.Value)],
            cancellationToken
        );
        await AccountErasure.ApplyAsync(dbContext, deletions, cancellationToken);
    }

    public async Task<IReadOnlySet<Guid>> RegisterMessagesAsync(
        IReadOnlyCollection<Guid> messageIds,
        CancellationToken cancellationToken
    )
    {
        HashSet<Guid> registered = [];
        if (messageIds.Count == 0)
        {
            return registered;
        }

        await using NpgsqlCommand command = CreateCommand(
            incremental ? RegisterIncrementSql : RegisterSql
        );
        command.Parameters.Add(Uuid(GenerationIdParameter, generationId));
        command.Parameters.Add(Array("message_ids", NpgsqlDbType.Uuid, messageIds.ToArray()));

        await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            registered.Add(reader.GetGuid(0));
        }

        return registered;
    }

    public async Task ApplyAsync(WarehouseDelta delta, CancellationToken cancellationToken)
    {
        if (delta.Contexts.Count > 0)
            await StageContextsAsync(delta.Contexts, cancellationToken);

        if (delta.Facts.Count > 0)
            await StageActionFactsAsync(delta.Facts, cancellationToken);

        if (delta.Players.Count > 0)
        {
            await using NpgsqlCommand players = CreateCommand(ApplyPlayersSql);
            players.Parameters.Add(Uuid(GenerationIdParameter, generationId));
            players.Parameters.Add(
                Array(
                    "player_ids",
                    NpgsqlDbType.Text,
                    delta.Players.Select(p => p.PlayerId).ToArray()
                )
            );
            players.Parameters.Add(
                Array(
                    "total_actions",
                    NpgsqlDbType.Bigint,
                    delta.Players.Select(p => p.TotalActions).ToArray()
                )
            );
            players.Parameters.Add(
                Array(
                    "last_action_ats",
                    NpgsqlDbType.TimestampTz,
                    delta.Players.Select(p => p.LastActionAt.UtcDateTime).ToArray()
                )
            );
            await players.ExecuteNonQueryAsync(cancellationToken);
        }

        if (delta.Actions.Count > 0)
        {
            await using NpgsqlCommand actions = CreateCommand(ApplyActionsSql);
            actions.Parameters.Add(Uuid(GenerationIdParameter, generationId));
            actions.Parameters.Add(
                Array(
                    "player_ids",
                    NpgsqlDbType.Text,
                    delta.Actions.Select(a => a.PlayerId).ToArray()
                )
            );
            actions.Parameters.Add(
                Array(
                    "action_types",
                    NpgsqlDbType.Text,
                    delta.Actions.Select(a => a.ActionType).ToArray()
                )
            );
            actions.Parameters.Add(
                Array(
                    "action_counts",
                    NpgsqlDbType.Bigint,
                    delta.Actions.Select(a => a.ActionCount).ToArray()
                )
            );
            actions.Parameters.Add(
                Array(
                    "value_totals",
                    NpgsqlDbType.Numeric,
                    delta.Actions.Select(a => a.ValueTotal).ToArray()
                )
            );
            await actions.ExecuteNonQueryAsync(cancellationToken);
        }

        if (delta.Participations.Count > 0)
            await StageParticipationsAsync(delta.Participations, cancellationToken);

        // A counter upsert leaves sibling columns to their defaults when it creates a row.
        foreach (
            var counter in delta.HeroCounters.GroupBy(value => value.Key, StringComparer.Ordinal)
        )
        {
            HeroCounterStorage storage = HeroCounterStorage.ByKey[counter.Key];
            await using NpgsqlCommand command = CreateCommand(
                $"""
                INSERT INTO {storage.Table} AS s (generation_id, hero_id, {storage.Column})
                SELECT @generation_id, d.hero_id, d.count
                FROM unnest(@hero_ids, @counts) AS d(hero_id, count)
                ON CONFLICT (generation_id, hero_id) DO UPDATE SET
                    {storage.Column} = s.{storage.Column} + excluded.{storage.Column}
                """
            );
            command.Parameters.Add(Uuid(GenerationIdParameter, generationId));
            command.Parameters.Add(
                Array(
                    "hero_ids",
                    NpgsqlDbType.Text,
                    counter.Select(value => value.HeroId).ToArray()
                )
            );
            command.Parameters.Add(
                Array("counts", NpgsqlDbType.Bigint, counter.Select(value => value.Count).ToArray())
            );
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    // One fact per hero and message, independent of the player-level deduplication.
    // A context belongs to its own business key. In particular, wallet entries
    // must not enter the public player counters or the legacy GoldEarned sums.
    private Task<int> StageContextsAsync(
        IReadOnlyList<ContextFact> contexts,
        CancellationToken token
    )
    {
        string json = System.Text.Json.JsonSerializer.Serialize(contexts);
        return dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO warehouse_context_records(generation_id,message_id,transaction_id,occurred_at,received_at,event_type,body)
            SELECT {generationId},"MessageId","TransactionId","OccurredAt","ReceivedAt","EventType","Body"::jsonb
            FROM jsonb_to_recordset({json}::jsonb) AS c("MessageId" uuid,"TransactionId" uuid,"OccurredAt" timestamptz,
                "ReceivedAt" timestamptz,"EventType" text,"Body" text)
            """,
            token
        );
    }

    // Send a single parameter for the batch, including nullable columns on mixed events.
    private Task<int> StageActionFactsAsync(
        IReadOnlyList<PlayerAction> actions,
        CancellationToken token
    )
    {
        var facts = actions
            .Where(a => a.Context != null && a.HeroId != null)
            .Select(a => new
            {
                message_id = a.MessageId,
                transaction_id = a.Context!.TransactionId,
                schema_version = a.Context.SchemaVersion,
                received_at = a.Context.ReceivedAt,
                occurred_at = a.OccurredAt,
                player_id = a.PlayerId,
                hero_id = a.HeroId,
                action_type = a.ActionType,
                action_unit = a.Context.Unit,
                value = a.Value,
                game_session_id = a.Context.SessionId,
                dungeon_id = a.Participation?.DungeonId,
                initial_floor = a.Context.InitialFloor,
                party_size = a.PartySize > 0 ? (int?)a.PartySize : null,
                is_creator = a.Context.IsCreator,
                leave_reason = a.Context.LeaveReason,
                award_id = a.Context.AwardId,
                won = a.Participation?.Won,
                abandoned = a.Participation?.Abandoned,
                final_floor = a.Participation?.FinalFloor,
                evidence = a.EvidenceJson is null
                    ? null
                    : System.Text.Json.JsonSerializer.Deserialize<object>(a.EvidenceJson),
            });
        string json = System.Text.Json.JsonSerializer.Serialize(facts);
        return dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO warehouse_action_facts
                (generation_id, message_id, transaction_id, schema_version, received_at, occurred_at,
                 player_id, hero_id, action_type, action_unit, value, game_session_id, dungeon_id,
                 initial_floor, party_size, is_creator, leave_reason, award_id, won, abandoned, final_floor, evidence)
            SELECT {generationId}, f.* FROM jsonb_to_recordset({json}::jsonb) AS f(
                message_id uuid, transaction_id uuid, schema_version int, received_at timestamptz,
                occurred_at timestamptz, player_id text, hero_id text, action_type text,
                action_unit text, value numeric, game_session_id uuid, dungeon_id uuid,
                initial_floor bigint, party_size int, is_creator boolean, leave_reason int,
                award_id uuid, won boolean, abandoned boolean, final_floor bigint, evidence jsonb)
            """,
            token
        );
    }

    private Task<int> StageParticipationsAsync(
        IReadOnlyList<RunParticipation> facts,
        CancellationToken token
    ) =>
        dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO warehouse_run_participants (generation_id, message_id, dungeon_id, game_session_id, hero_id, won, ended_at, final_floor, abandoned)
            SELECT {generationId}, f.* FROM unnest(
                {facts.Select(f => f.MessageId).ToArray()}, {facts.Select(f =>
                f.DungeonId
            ).ToArray()},
                {facts.Select(f => f.GameSessionId).ToArray()}, {facts.Select(f =>
                f.HeroId
            ).ToArray()},
                {facts.Select(f => f.Won).ToArray()},
                {facts.Select(f => f.EndedAt).ToArray()},
                {facts.Select(f => f.FinalFloor).ToArray()},
                {facts.Select(f => f.Abandoned).ToArray()}
            ) AS f
            """,
            token
        );

    public async Task ApplyHeroRankingsAsync(
        IReadOnlyList<HeroRankingDelta> changes,
        CancellationToken cancellationToken
    )
    {
        if (changes.Count == 0)
            return;

        await using NpgsqlCommand heroes = CreateCommand(ApplyHeroesSql);
        heroes.Parameters.Add(Uuid(GenerationIdParameter, generationId));
        heroes.Parameters.Add(
            Array("hero_ids", NpgsqlDbType.Text, changes.Select(h => h.HeroId).ToArray())
        );
        heroes.Parameters.Add(
            Array("hero_player_ids", NpgsqlDbType.Text, changes.Select(h => h.PlayerId).ToArray())
        );
        heroes.Parameters.Add(
            Array("hero_class_ids", NpgsqlDbType.Text, changes.Select(h => h.HeroClassId).ToArray())
        );
        heroes.Parameters.Add(
            Array(
                "hero_total_xps",
                NpgsqlDbType.Bigint,
                changes.Select(h => h.TotalXpAfter).ToArray()
            )
        );
        heroes.Parameters.Add(
            Array("hero_levels", NpgsqlDbType.Integer, changes.Select(h => h.Level).ToArray())
        );
        heroes.Parameters.Add(
            Array(
                "first_seen_ats",
                NpgsqlDbType.TimestampTz,
                changes.Select(h => h.FirstSeenAt.UtcDateTime).ToArray()
            )
        );
        heroes.Parameters.Add(
            Array(
                "hero_last_activity_ats",
                NpgsqlDbType.TimestampTz,
                changes.Select(h => h.LastActivityAt.UtcDateTime).ToArray()
            )
        );
        await heroes.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        // The tracked rebuild carries the checkpoint: saved in the same transaction.
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync() => transaction.DisposeAsync();

    private NpgsqlCommand CreateCommand(string sql) =>
        new(sql, (NpgsqlConnection)dbContext.Database.GetDbConnection())
        {
            Transaction = (NpgsqlTransaction)transaction.GetDbTransaction(),
        };

    private static NpgsqlParameter Uuid(string name, Guid value) =>
        new(name, NpgsqlDbType.Uuid) { Value = value };

    // Npgsql combines the array marker with the element type, though its enum is not [Flags].
    private static NpgsqlParameter Array<T>(string name, NpgsqlDbType elementType, T[] values) =>
        new(name, (NpgsqlDbType)((int)NpgsqlDbType.Array | (int)elementType)) { Value = values };
}
