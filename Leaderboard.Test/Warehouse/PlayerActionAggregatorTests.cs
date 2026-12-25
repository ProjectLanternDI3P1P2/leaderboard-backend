using FluentAssertions;
using Leaderboard.Domain.Services;
using Leaderboard.Domain.ValueObjects;

namespace Leaderboard.Test.Warehouse;

public class PlayerActionAggregatorTests
{
    private const string ParticipantJoined = "player.game-session-participant-joined";
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

    private static PlayerAction Action(string playerId, string type, decimal value, int minute) =>
        new(Guid.NewGuid(), playerId, type, value, Now.AddMinutes(minute));

    [Fact]
    public void Import_is_an_observation_and_keeps_the_last_real_action()
    {
        var baseline = Action("ari", "player.dungeon-progress-recorded", 0, 15) with
        {
            IsBaseline = true,
        };
        var delta = PlayerActionAggregator.Aggregate([Action("ari", "login", 0, 3), baseline]);
        delta
            .Players.Should()
            .ContainSingle()
            .Which.Should()
            .Be(new PlayerStatisticsDelta("ari", 1, Now.AddMinutes(3)));
        delta.Actions.Should().ContainSingle().Which.ActionType.Should().Be("login");
    }

    [Fact]
    public void Aggregate_Actions_SumsPerPlayerAndPerActionType()
    {
        // Arrange
        PlayerAction[] actions =
        [
            Action("ari", "attack", 10m, 1),
            Action("ari", "attack", 5.5m, 3),
            Action("ari", "potion", 0m, 2),
            Action("bo", "attack", 7m, 4),
        ];

        // Act
        WarehouseDelta delta = PlayerActionAggregator.Aggregate(actions);

        // Assert
        delta
            .Players.Should()
            .BeEquivalentTo([
                new PlayerStatisticsDelta("ari", 3, Now.AddMinutes(3)),
                new PlayerStatisticsDelta("bo", 1, Now.AddMinutes(4)),
            ]);
        delta
            .Actions.Should()
            .BeEquivalentTo([
                new PlayerActionStatisticsDelta("ari", "attack", 2, 15.5m),
                new PlayerActionStatisticsDelta("ari", "potion", 1, 0m),
                new PlayerActionStatisticsDelta("bo", "attack", 1, 7m),
            ]);
    }

    [Fact]
    public void Aggregate_ParticipantJoins_CountsEachHeroIndependentlyOfOtherActions()
    {
        PlayerAction[] actions =
        [
            Action("ari", ParticipantJoined, 0m, 1) with
            {
                HeroId = "hero-1",
            },
            Action("ari", ParticipantJoined, 0m, 2) with
            {
                HeroId = "hero-2",
            },
            Action("ari", ParticipantJoined, 0m, 3) with
            {
                HeroId = "hero-1",
            },
            Action("ari", "player.game-session-participant-left", 0m, 4) with
            {
                HeroId = "hero-1",
            },
        ];

        WarehouseDelta delta = PlayerActionAggregator.Aggregate(actions);
        delta
            .HeroCounters.Should()
            .BeEquivalentTo([
                new HeroCounterDelta(HeroCounterDefinition.LobbiesJoined, "hero-1", 2),
                new HeroCounterDelta(HeroCounterDefinition.LobbiesJoined, "hero-2", 1),
            ]);
        delta.Players.Should().ContainSingle().Which.TotalActions.Should().Be(4);

        WarehouseDelta legacy = PlayerActionAggregator.Aggregate(actions, heroStatisticsVersion: 0);
        legacy.HeroCounters.Should().BeEmpty();
        legacy.Actions.Should().BeEquivalentTo(delta.Actions);
    }

    [Fact]
    public void Aggregate_SplitIntoBatches_AddsUpToTheSameTotals()
    {
        // Arrange
        Random random = new(42);
        List<PlayerAction> actions =
        [
            .. Enumerable
                .Range(0, 500)
                .Select(i =>
                    Action(
                        $"player-{random.Next(7)}",
                        $"type-{random.Next(3)}",
                        (decimal)Math.Round(random.NextDouble() * 100, 3),
                        i
                    )
                ),
        ];

        // Act
        WarehouseDelta whole = PlayerActionAggregator.Aggregate(actions);
        List<PlayerStatisticsDelta> summed =
        [
            .. actions
                .Chunk(37)
                .SelectMany(batch => PlayerActionAggregator.Aggregate(batch).Players)
                .GroupBy(delta => delta.PlayerId)
                .Select(group => new PlayerStatisticsDelta(
                    group.Key,
                    group.Sum(d => d.TotalActions),
                    group.Max(d => d.LastActionAt)
                )),
        ];

        // Assert
        summed.Should().BeEquivalentTo(whole.Players);
    }

    [Fact]
    public void Aggregate_NoAction_ReturnsAnEmptyDelta()
    {
        // Act
        WarehouseDelta delta = PlayerActionAggregator.Aggregate([]);

        // Assert
        delta.Players.Should().BeEmpty();
        delta.Actions.Should().BeEmpty();
    }
}
