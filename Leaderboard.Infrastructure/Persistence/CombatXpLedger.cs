using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Services;
using Leaderboard.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Reward.Contracts.Events.V1;

namespace Leaderboard.Infrastructure.Persistence;

/// <summary>The proposed recipients, decisions, credits and pending events commit together.</summary>
public sealed class CombatXpLedger(LeaderboardDbContext database, IClock clock)
{
    public async Task CreditAsync(
        CombatXp reward,
        IReadOnlyDictionary<Guid, DateTimeOffset> departures,
        DateTimeOffset receivedAt,
        CancellationToken cancellationToken
    )
    {
        var receipt = Snapshot(reward, receivedAt);
        var checkedAt = clock.UtcNow;
        await using var transaction = await database.Database.BeginTransactionAsync(
            cancellationToken
        );

        // The receipt also fences a replay after every candidate was excluded. Legacy
        // credits predate receipts and must still block a new roll for the same combat.
        await LockAsync(receipt.SourceMessageId, 271826, cancellationToken);
        await LockAsync(receipt.CombatId, 271827, cancellationToken);
        if (
            await database.CombatXpReceipts.AnyAsync(
                r => r.CombatId == receipt.CombatId || r.SourceMessageId == receipt.SourceMessageId,
                cancellationToken
            )
            || await database.HeroXpAwards.AnyAsync(
                a => a.CombatId == receipt.CombatId,
                cancellationToken
            )
        )
            return;
        database.CombatXpReceipts.Add(receipt);

        // Always acquire hero locks in the same order across overlapping parties.
        foreach (
            var actor in reward.Combat.Participants.OrderBy(p => p.HeroId, StringComparer.Ordinal)
        )
        {
            Guid heroId = Guid.Parse(actor.HeroId);
            DateTimeOffset? leftAt = departures.TryGetValue(heroId, out var departure)
                ? departure.ToUniversalTime()
                : null;
            var decision = new CombatXpDecision
            {
                CombatId = receipt.CombatId,
                HeroId = heroId,
                PlayerId = Guid.Parse(actor.PlayerId),
                CheckedAt = checkedAt,
                LeftAt = leftAt,
                Eligible = leftAt is null || leftAt >= receipt.OccurredAt,
            };
            database.CombatXpDecisions.Add(decision);
            if (decision.Eligible)
                await CreditHeroAsync(receipt, decision, cancellationToken);
        }
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static CombatXpReceipt Snapshot(CombatXp reward, DateTimeOffset receivedAt)
    {
        var combat = reward.Combat;
        return new CombatXpReceipt
        {
            CombatId = Guid.Parse(combat.CombatId),
            SourceMessageId = Guid.Parse(reward.MessageId),
            DungeonMessageId = Guid.Parse(combat.MessageId),
            RunId = Guid.Parse(combat.RunId),
            SessionId = Guid.Parse(combat.GameSessionId),
            DungeonLevel = combat.DungeonLevel,
            Floor = combat.Floor,
            PartySize = combat.PartySize == 0 ? null : combat.PartySize,
            FormulaVersion = reward.FormulaVersion,
            SchemaVersion = 1,
            Amount = reward.Amount,
            OccurredAt = combat.OccurredAt.ToDateTimeOffset(),
            ReceivedAt = receivedAt,
        };
    }

    private async Task CreditHeroAsync(
        CombatXpReceipt receipt,
        CombatXpDecision decision,
        CancellationToken cancellationToken
    )
    {
        await LockAsync(decision.HeroId, 271828, cancellationToken);
        long previous = await database
            .HeroXpAwards.Where(a => a.HeroId == decision.HeroId && a.CombatId != null)
            .MaxAsync(a => (long?)a.TotalXpAfter, cancellationToken)
            ?? 0;
        long total = checked(previous + receipt.Amount);
        int before = HeroProgress.FromTotal(previous).Level;
        int after = HeroProgress.FromTotal(total).Level;

        database.HeroXpAwards.Add(
            new HeroXpAward
            {
                Id = Guid.NewGuid(),
                CombatId = receipt.CombatId,
                HeroId = decision.HeroId,
                PlayerId = decision.PlayerId,
                RunId = receipt.RunId,
                SessionId = receipt.SessionId,
                SourceMessageId = receipt.SourceMessageId,
                Amount = receipt.Amount,
                TotalXpAfter = total,
                PreviousLevel = before,
                NewLevel = after,
                LevelUpId = after > before ? Guid.NewGuid() : null,
                OccurredAt = receipt.OccurredAt,
                CreditedAt = clock.UtcNow,
                CurveVersion = HeroProgress.CurveVersion,
            }
        );
    }

    private Task LockAsync(Guid id, int seed, CancellationToken cancellationToken) =>
        database.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString("D")}, {seed}))",
            cancellationToken
        );
}
