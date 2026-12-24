using Leaderboard.Application.Features.HeroRanking;
using Microsoft.EntityFrameworkCore;

namespace Leaderboard.Infrastructure.Persistence.Repositories;

public sealed partial class HeroRankingQueries
{
    public async Task<IReadOnlyList<WalletStatistics>> GetWalletStatisticsAsync(
        Guid playerId,
        CancellationToken token
    ) =>
        await dbContext
            .Database.SqlQuery<WalletStatistics>(
                $"""
                SELECT wallet_id AS "WalletId", currency AS "Currency",scale AS "Scale",coverage_start AS "CoverageStart",ledger_seq AS "LedgerSequence",
                     gold_earned::text AS "GoldEarned",gold_spent::text AS "GoldSpent",gold_balance::text AS "GoldBalance",
                     largest_gold_gain::text AS "LargestGoldGain",peak_gold_balance::text AS "PeakGoldBalance"
                FROM warehouse_wallet_statistics WHERE owner_kind='player' AND owner_id={playerId.ToString(
                    "D"
                )}
                ORDER BY currency,wallet_id
                """
            )
            .ToListAsync(token);
}
