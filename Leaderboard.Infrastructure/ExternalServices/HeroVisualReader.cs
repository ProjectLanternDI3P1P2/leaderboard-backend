using System.Collections.Concurrent;
using Grpc.Core;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Application.Ports;
using Player.Contracts.V1;
using Reward.Contracts.V1;

namespace Leaderboard.Infrastructure.ExternalServices;

public sealed class HeroVisualReader(
    PlayerHeroService.PlayerHeroServiceClient? player = null,
    RewardInventoryService.RewardInventoryServiceClient? rewards = null
) : IHeroVisualReader
{
    public async Task<IReadOnlyDictionary<string, HeroVisual>> ReadAsync(
        IEnumerable<string> heroIds,
        CancellationToken cancellationToken
    )
    {
        var visuals = new ConcurrentDictionary<string, HeroVisual>();
        if (player is null)
            return visuals;

        // Cap request fan-out and give cosmetics a total latency budget for the page.
        var deadline = DateTime.UtcNow.AddSeconds(1);
        await Parallel.ForEachAsync(
            heroIds.Distinct(StringComparer.Ordinal),
            new ParallelOptions
            {
                MaxDegreeOfParallelism = 8,
                CancellationToken = cancellationToken,
            },
            async (id, token) =>
            {
                if (
                    DateTime.UtcNow >= deadline
                    || !Guid.TryParse(id, out var heroId)
                    || heroId == Guid.Empty
                )
                    return;

                await ReadHeroAsync(id, heroId, deadline, visuals, token);
            }
        );
        return visuals;
    }

    private async Task ReadHeroAsync(
        string id,
        Guid heroId,
        DateTime deadline,
        ConcurrentDictionary<string, HeroVisual> visuals,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var appearance = await player!.GetHeroAppearanceAsync(
                new GetHeroAppearanceRequest { HeroId = id },
                deadline: deadline,
                cancellationToken: cancellationToken
            );
            if (!Guid.TryParse(appearance.HeroId, out var owner) || owner != heroId)
                return;

            visuals[id] = new HeroVisual(
                new PublicHeroAppearance(
                    appearance.Gender,
                    appearance.SkinTone,
                    appearance.HairStyle,
                    appearance.HasHairColor ? appearance.HairColor : null
                ),
                await ReadEquipmentAsync(id, heroId, deadline, cancellationToken)
            );
        }
        catch (RpcException) when (!cancellationToken.IsCancellationRequested)
        {
            // The ranking and profile still load if a hero no longer exists or Player is down.
        }
    }

    private async Task<IReadOnlyList<PublicHeroEquipmentItem>?> ReadEquipmentAsync(
        string id,
        Guid heroId,
        DateTime deadline,
        CancellationToken cancellationToken
    )
    {
        if (rewards is null)
            return null;

        try
        {
            var reply = await rewards.GetActiveEquipmentAsync(
                new GetActiveEquipmentRequest { HeroId = id },
                deadline: deadline,
                cancellationToken: cancellationToken
            );
            if (!Guid.TryParse(reply.HeroId, out var owner) || owner != heroId)
                return null;

            return
            [
                .. reply
                    .Slots.Where(slot => slot.EquippedItem is not null)
                    .Select(slot => slot.EquippedItem)
                    .DistinctBy(item => item.ItemInstanceId)
                    .Select(item => new PublicHeroEquipmentItem(item.Type, item.Name, item.Rarity)
                    {
                        VisualKey = item.VisualKey,
                    }),
            ];
        }
        catch (RpcException exception) when (!cancellationToken.IsCancellationRequested)
        {
            return exception.StatusCode == StatusCode.NotFound ? [] : null;
        }
    }
}
