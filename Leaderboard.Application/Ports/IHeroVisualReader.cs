using Leaderboard.Application.Features.HeroRanking;

namespace Leaderboard.Application.Ports;

public interface IHeroVisualReader
{
    Task<IReadOnlyDictionary<string, HeroVisual>> ReadAsync(
        IEnumerable<string> heroIds,
        CancellationToken cancellationToken
    );
}
