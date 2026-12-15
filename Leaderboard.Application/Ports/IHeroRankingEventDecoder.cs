using Leaderboard.Domain.Entities;
using Leaderboard.Domain.ValueObjects;

namespace Leaderboard.Application.Ports;

public interface IHeroRankingEventDecoder
{
    IReadOnlyList<DungeonVictory> DecodeDungeonVictories(RawEvent rawEvent);

    IReadOnlyList<HeroRankingChange> Decode(RawEvent rawEvent);
}
