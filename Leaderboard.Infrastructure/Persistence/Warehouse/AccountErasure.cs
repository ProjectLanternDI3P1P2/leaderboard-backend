using Google.Protobuf;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Leaderboard.Infrastructure.Persistence.Warehouse;

internal sealed record AccountErasure(RawEvent Receipt, string PlayerId)
{
    public static AccountErasure? Read(RawEvent receipt)
    {
        if (
            receipt
            is not {
                ParseStatus: "Valid",
                Type: "player.account-deleted",
                Version: 1,
                MessageId: Guid id,
                ValidationErrors.Length: 0,
            }
        )
            return null;

        // Both live deliveries and archived receipts must match the Player contract.
        GameEventEnvelope message;
        try
        {
            message = GameEventEnvelope.Parser.ParseFrom(receipt.Payload);
        }
        catch (InvalidProtocolBufferException)
        {
            return null;
        }
        if (
            message.PlayerAccountDeleted is not { } deletion
            || message.MessageId != id.ToString("D")
            || (receipt.BrokerMessageId is { } brokerId && brokerId != message.MessageId)
            || (receipt.RoutingKey is { } key && key != "player.account-deleted.v1")
            || GameEventContract.Validate(message).Count != 0
        )
            return null;

        return new AccountErasure(receipt, deletion.PlayerId);
    }

    public static async Task ApplyAsync(
        LeaderboardDbContext db,
        IEnumerable<AccountErasure> deletions,
        CancellationToken token
    )
    {
        string[] ids = deletions.Select(item => item.PlayerId).Distinct().ToArray();
        if (ids.Length == 0)
            return;

        await db.Database.ExecuteSqlAsync(
            $"SELECT warehouse_erase_player_achievements({ids})",
            token
        );
        await db
            .HeroRankingSnapshots.Where(hero =>
                hero.PlayerId != null && ids.Contains(hero.PlayerId)
            )
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(hero => hero.HeroName, "Anonymous hero")
                        .SetProperty(hero => hero.PlayerName, (string?)null)
                        .SetProperty(hero => hero.PublicHandle, (string?)null),
                token
            );
        await db
            .HeroRankings.Where(hero => hero.PlayerId != null && ids.Contains(hero.PlayerId))
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(hero => hero.HeroName, "Anonymous hero")
                        .SetProperty(hero => hero.PlayerName, (string?)null),
                token
            );
    }
}
