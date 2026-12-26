using System.Globalization;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Infrastructure.Statistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace Leaderboard.Infrastructure.Persistence.Repositories;

public sealed partial class HeroRankingQueries
{
    public async Task<StatisticsExplorer> GetExplorerAsync(
        StatisticsRequest request,
        CancellationToken token
    )
    {
        List<Observation> rows = [];
        if (useDemoRanking || !dbContext.Database.IsNpgsql())
            return ExplorerCatalogue.Build(request, null, rows);

        // Fetch current Player data before opening a consistent warehouse snapshot.
        if (request.Category == StatisticsRequest.AccountCategory)
            await AddProfileAsync(request, rows, token);

        await using var tx = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.RepeatableRead,
            token
        );
        var asOf = await ActiveGeneration()
            .Select(s => s.ConsolidatedUntil)
            .SingleOrDefaultAsync(token);
        if (asOf.HasValue)
        {
            // JIT compilation of the nested analytics views can dominate a single-hero read.
            await dbContext.Database.ExecuteSqlRawAsync(
                "SET LOCAL jit=off; SET LOCAL TIME ZONE 'UTC'",
                token
            );
            await ReadCategoryAsync(request, rows, tx, token);
            await AddMissingCountersAsync(request, rows, token);
        }
        await tx.CommitAsync(token);
        return ExplorerCatalogue.Build(request, asOf, rows);
    }

    // A published counter can be zero before the first matching run or lobby exists.
    // Reuse the summary's version checks. Older generations must leave new counters unknown.
    private async Task AddMissingCountersAsync(
        StatisticsRequest request,
        List<Observation> rows,
        CancellationToken token
    )
    {
        var missing = ExplorerCatalogue.MissingCounters(request.Category, rows);
        if (missing.Count == 0)
            return;
        var summary = await GetStatisticsAsync(request.HeroId.ToString("D"), token);
        foreach (var counter in summary.Statistics)
            if (missing.Contains(counter.Key))
                rows.Add(
                    new(counter.Key, null, counter.Value.ToString(CultureInfo.InvariantCulture))
                );
    }

    private async Task AddProfileAsync(
        StatisticsRequest request,
        List<Observation> rows,
        CancellationToken token
    )
    {
        var owner = await ReadOwnerAsync(
            request.PlayerId.ToString("D"),
            request.HeroId.ToString("D"),
            token
        );
        if (owner == null)
            return;
        void Add(string key, int value) =>
            rows.Add(new(key, null, value.ToString(CultureInfo.InvariantCulture)));
        Add("account_sessions", owner.Counters.CompletedSessionCount);
        Add("account_ng_plus", owner.NewGamePlusLevel);
        Add("account_max_level", owner.Heroes.Max(hero => hero.Level));
        Add("active_heroes", owner.Heroes.Length);
    }

    private async Task ReadCategoryAsync(
        StatisticsRequest request,
        List<Observation> rows,
        IDbContextTransaction tx,
        CancellationToken token
    )
    {
        await using var command = dbContext.Database.GetDbConnection().CreateCommand();
        command.Transaction = tx.GetDbTransaction();
        var query = ExplorerCatalogue.Query(request.Category);
        command.CommandText = query.Sql;
        command.Parameters.Add(new NpgsqlParameter("hero", request.HeroId.ToString("D")));
        command.Parameters.Add(new NpgsqlParameter("player", request.PlayerId.ToString("D")));
        if (query.Labels is { } labels)
            command.Parameters.Add(
                new NpgsqlParameter("labels", NpgsqlDbType.Jsonb) { Value = labels }
            );
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
        {
            rows.Add(
                new(
                    reader.GetString(0),
                    reader.IsDBNull(1) ? null : reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2),
                    !reader.IsDBNull(3) && reader.GetBoolean(3),
                    reader.FieldCount > 4 && !reader.IsDBNull(4) && reader.GetBoolean(4)
                )
            );
        }
    }
}
