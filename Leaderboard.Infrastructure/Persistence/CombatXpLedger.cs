using Leaderboard.Domain.Entities;
using Leaderboard.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Reward.Contracts.Events.V1;

namespace Leaderboard.Infrastructure.Persistence;

/// <summary>All combat participants, their totals and pending events commit together.</summary>
public sealed class CombatXpLedger(LeaderboardDbContext database)
{
    public async Task CreditAsync(
        CombatXp reward,
        IReadOnlyDictionary<Guid, DateTimeOffset> departures,
        CancellationToken cancellationToken
    )
    {
        RewardedCombat combat = reward.Combat;
        Guid combatId = Guid.Parse(combat.CombatId);
        DateTimeOffset endedAt = combat.OccurredAt.ToDateTimeOffset();
        await using var transaction = await database.Database.BeginTransactionAsync(
            cancellationToken
        );

        // A replay with a new transport ID must not create credits, even if its roster changed.
        await LockAsync(combatId, 271827, cancellationToken);
        if (await database.HeroXpAwards.AnyAsync(a => a.CombatId == combatId, cancellationToken))
            return;

        // Always acquire hero locks in the same order across overlapping parties.
        foreach (var actor in combat.Participants.OrderBy(p => p.HeroId, StringComparer.Ordinal))
        {
            Guid heroId = Guid.Parse(actor.HeroId);
            if (departures.TryGetValue(heroId, out var leftAt) && leftAt < endedAt)
                continue;
            await LockAsync(heroId, 271828, cancellationToken);
            long previous =
                await database
                    .HeroXpAwards.Where(a => a.HeroId == heroId && a.CombatId != null)
                    .MaxAsync(a => (long?)a.TotalXpAfter, cancellationToken)
                ?? 0;
            long total = checked(previous + reward.Amount);
            int before = HeroProgress.FromTotal(previous).Level;
            int after = HeroProgress.FromTotal(total).Level;

            database.HeroXpAwards.Add(
                new HeroXpAward
                {
                    Id = Guid.NewGuid(),
                    CombatId = combatId,
                    HeroId = heroId,
                    PlayerId = Guid.Parse(actor.PlayerId),
                    RunId = Guid.Parse(combat.RunId),
                    SessionId = Guid.Parse(combat.GameSessionId),
                    SourceMessageId = Guid.Parse(reward.MessageId),
                    Amount = reward.Amount,
                    TotalXpAfter = total,
                    PreviousLevel = before,
                    NewLevel = after,
                    LevelUpId = after > before ? Guid.NewGuid() : null,
                    OccurredAt = endedAt,
                }
            );
        }
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private Task LockAsync(Guid id, int seed, CancellationToken cancellationToken) =>
        database.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString("D")}, {seed}))",
            cancellationToken
        );
}
