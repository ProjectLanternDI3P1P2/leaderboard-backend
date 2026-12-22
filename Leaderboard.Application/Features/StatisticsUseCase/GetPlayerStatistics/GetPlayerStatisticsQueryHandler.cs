using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Repositories;
using MediatR;

namespace Leaderboard.Application.Features.StatisticsUseCase.GetPlayerStatistics;

public sealed class GetPlayerStatisticsQueryHandler(IWarehouseReadRepository warehouse)
    : IRequestHandler<GetPlayerStatisticsQuery, GetPlayerStatisticsResult>
{
    public async Task<GetPlayerStatisticsResult> Handle(
        GetPlayerStatisticsQuery request,
        CancellationToken cancellationToken
    )
    {
        WarehouseState? state = await warehouse.GetStateAsync(cancellationToken);
        if (
            state
            is not {
                ActiveGenerationId: { } generationId,
                ConsolidatedUntil: { } consolidatedUntil
            }
        )
        {
            throw NotFound(request.PlayerId);
        }

        PlayerStatistics statistics = await warehouse.GetPlayerStatisticsAsync(
            generationId,
            request.PlayerId,
            cancellationToken
        ) ?? throw NotFound(request.PlayerId);

        IReadOnlyList<PlayerActionStatistics> actions =
            await warehouse.GetPlayerActionStatisticsAsync(
                statistics.GenerationId,
                request.PlayerId,
                cancellationToken
            );

        return new GetPlayerStatisticsResult(
            statistics.PlayerId,
            statistics.TotalActions,
            statistics.LastActionAt,
            consolidatedUntil,
            [
                .. actions.Select(action => new PlayerActionStatisticsResult(
                    action.ActionType,
                    action.ActionCount,
                    action.ValueTotal
                )),
            ]
        );
    }

    private static KeyNotFoundException NotFound(string playerId) =>
        new($"No statistics found for PlayerId '{playerId}'.");
}
