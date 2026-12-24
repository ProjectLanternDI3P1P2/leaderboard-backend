using Leaderboard.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;
using Progression.Combat.V1;

namespace Leaderboard.Infrastructure.Persistence;

/// <summary>One durable eligibility decision per admitted fighter, including losses and KOs.</summary>
public sealed class CombatAcceptanceLedger(LeaderboardDbContext db)
{
    public Task<bool> IsRecordedAsync(Guid combatId, CancellationToken token) =>
        db
            .Database.SqlQuery<bool>(
                $"SELECT EXISTS (SELECT FROM combat_acceptances WHERE combat_id={combatId}) AS \"Value\""
            )
            .SingleAsync(token);

    public async Task RecordAsync(
        CombatResolved combat,
        IReadOnlyDictionary<Guid, DateTimeOffset> departures,
        DateTimeOffset checkedAt,
        CancellationToken token
    )
    {
        Guid combatId = Guid.Parse(combat.CombatId);
        Guid acceptanceId = Guid.Parse(combat.MessageId);
        var ended = (combat.CombatEndedAt ?? combat.OccurredAt).ToDateTimeOffset();
        await using var tx = await db.Database.BeginTransactionAsync(token);
        // Share the XP lock so the first successful Player observation wins on both routes.
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({combat.CombatId}, 271827))",
            token
        );
        if (await IsRecordedAsync(combatId, token))
            return;
        var historical = await db
            .CombatXpDecisions.Where(d => d.CombatId == combatId)
            .ToDictionaryAsync(d => d.HeroId, token);
        foreach (var actor in combat.Participants)
        {
            var id = Guid.Parse(actor.HeroId);
            var prior = historical.GetValueOrDefault(id);
            DateTimeOffset? left =
                prior != null ? prior.LeftAt
                : departures.TryGetValue(id, out var at) ? at.ToUniversalTime()
                : null;
            bool present = prior?.Eligible ?? (left == null || left >= ended);
            var reason =
                !actor.StateKnown ? "unknown"
                : !present ? "left"
                : actor.KnockedOut ? "ko"
                : combat.Won ? "standing"
                : "lost";
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO combat_acceptances
                    (combat_id,acceptance_id,hero_id,player_id,run_id,session_id,encounter_id,floor,won,
                    ended_at,checked_at,left_at,present,knocked_out,state_known,reason,resolution_seq,time_origin,hp_end,mana_end,started_at)
                VALUES ({combatId},{acceptanceId},{id},{Guid.Parse(actor.PlayerId)},{Guid.Parse(
                    combat.RunId
                )},
                    {Guid.Parse(
                    combat.GameSessionId
                )},{combat.EncounterId},{combat.Floor},{combat.Won},{ended},
                    {prior?.CheckedAt
                    ?? checkedAt},{left},{present},{actor.KnockedOut},{actor.StateKnown},{reason},
                    {(long)combat.ResolutionSeq},{combat.TimeOrigin},
                    {(actor.HasHpEnd ? actor.HpEnd : (int?)null)}, {(actor.HasManaEnd ? actor.ManaEnd : (int?)null)},
                    {combat.CombatStartedAt?.ToDateTimeOffset()})
                """,
                token
            );
        }
        await tx.CommitAsync(token);
    }
}
