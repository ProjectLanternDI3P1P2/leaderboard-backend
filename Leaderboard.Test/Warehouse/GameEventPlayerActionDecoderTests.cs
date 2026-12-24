using FluentAssertions;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.ValueObjects;
using Leaderboard.Infrastructure.Warehouse;
using Leaderboard.Test.Collection;

namespace Leaderboard.Test.Warehouse;

public class GameEventPlayerActionDecoderTests
{
    private readonly GameEventPlayerActionDecoder decoder = new();

    [Theory]
    [InlineData("combat-completed-won.json")]
    [InlineData("combat-completed-lost.json")]
    [InlineData("run-ended-won.json")]
    [InlineData("run-ended-abandoned.json")]
    public void Simulated_results_are_valid_archives_but_never_competitive_facts(string file)
    {
        var message = EventFixtures.Load(file);
        foreach (bool simulated in new[] { false, true })
        {
            if (message.CombatCompleted is { } combat)
                combat.IsSimulated = simulated;
            else
                message.DungeonRunEnded.IsSimulated = simulated;

            GameEventContract.Validate(message).Should().BeEmpty();
            var raw = RawEventBuilder.FromEnvelope(message, RawEventBuilder.Origin);
            var facts = decoder.Decode(raw);
            if (simulated)
                facts.Should().BeEmpty();
            else
                facts.Should().NotBeEmpty();
        }
    }

    [Theory]
    [InlineData("skill-positive.json", 5)]
    [InlineData("skill-zero.json", 0)]
    [InlineData("consumable-used.json", 1)]
    [InlineData("item-stackable.json", 3)]
    [InlineData("gold-player-wallet.json", 40)]
    [InlineData("xp-awarded.json", 100)]
    [InlineData("level-up.json", 2)]
    public void Decode_NumericFacts_UsesTheQuantityInTheEventsOwnUnit(string file, int expected)
    {
        var message = EventFixtures.Load(file);
        decoder
            .Decode(RawEventBuilder.FromEnvelope(message, RawEventBuilder.Origin))
            .Should()
            .ContainSingle()
            .Which.Value.Should()
            .Be(expected);
    }

    [Fact]
    public void Decode_ParticipantJoined_RetainsTheJoiningHeroId()
    {
        var message = EventFixtures.Load("participant-creator.json");
        decoder
            .Decode(RawEventBuilder.FromEnvelope(message, RawEventBuilder.Origin))
            .Should()
            .ContainSingle()
            .Which.HeroId.Should()
            .Be(message.ParticipantJoined.Actor.HeroId);
    }

    [Fact]
    public void Decode_Catalogue_OnlyGameplayEventsContributeOncePerPlayer()
    {
        var messages = EventFixtures.Catalogue().ToArray();
        messages.Should().ContainSingle(message => message.PlayerAccountDeleted != null);
        foreach (var message in messages)
        {
            var actions = decoder.Decode(
                RawEventBuilder.FromEnvelope(message, RawEventBuilder.Origin)
            );
            if (message.PlayerAccountDeleted is not null)
            {
                actions.Should().BeEmpty("account deletion must not count as gameplay");
                continue;
            }
            actions.Should().NotBeEmpty();
            actions.Select(a => a.PlayerId).Should().OnlyHaveUniqueItems();
            actions
                .Should()
                .OnlyContain(a =>
                    a.MessageId == Guid.Parse(message.MessageId)
                    && a.ActionType == message.EventType
                    && a.OccurredAt == message.OccurredAt.ToDateTimeOffset()
                );
        }
    }

    [Fact]
    public void Decode_MaximumGoldAmount_PreservesTheExactIntegerValue()
    {
        var message = EventFixtures.Load("gold-player-wallet.json");
        message.GoldEarned.Amount = ulong.MaxValue;
        decoder
            .Decode(RawEventBuilder.FromEnvelope(message, RawEventBuilder.Origin))
            .Should()
            .ContainSingle()
            .Which.Value.Should()
            .Be((decimal)ulong.MaxValue);
    }

    [Fact]
    public void Decode_DungeonStart_RetainsEveryHeroAndCountsThePlayerOnce()
    {
        var message = EventFixtures.Load("run-started.json");
        var participants = message.DungeonRunStarted.Participants;
        participants.Add(
            new Actor { PlayerId = participants[0].PlayerId, HeroId = Guid.NewGuid().ToString() }
        );
        GameEventContract.Validate(message).Should().BeEmpty();
        var actions = decoder.Decode(RawEventBuilder.FromEnvelope(message, RawEventBuilder.Origin));
        actions
            .Select(action => action.HeroId)
            .Should()
            .BeEquivalentTo(participants.Select(actor => actor.HeroId));
        var delta = Leaderboard.Domain.Services.PlayerActionAggregator.Aggregate(actions);
        // Two heroes started the run: each also counts one run in a group.
        delta
            .HeroCounters.Should()
            .BeEquivalentTo(
                participants.SelectMany(actor =>
                    new[]
                    {
                        new HeroCounterDelta(
                            HeroCounterDefinition.DungeonsStarted,
                            actor.HeroId,
                            1
                        ),
                        new HeroCounterDelta(HeroCounterDefinition.RunsInParty, actor.HeroId, 1),
                    }
                )
            );
        delta.Players.Should().HaveCount(2).And.OnlyContain(player => player.TotalActions == 1);

        // Before the run sizes were told apart, a replay does not invent them.
        Leaderboard
            .Domain.Services.PlayerActionAggregator.Aggregate(
                actions,
                HeroCounterDefinition.ParticipationVersion
            )
            .HeroCounters.Select(counter => counter.Key)
            .Should()
            .OnlyContain(key => key == HeroCounterDefinition.DungeonsStarted);

        var legacy = Leaderboard.Domain.Services.PlayerActionAggregator.Aggregate(
            actions,
            HeroCounterDefinition.LobbyVersion
        );
        legacy.HeroCounters.Should().BeEmpty();
        legacy.Players.Should().BeEquivalentTo(delta.Players);
    }

    [Fact]
    public void Decode_UnreadableInvalidAndUnknownEvents_ContributeNothing()
    {
        decoder.Decode(RawEventBuilder.Unreadable(RawEventBuilder.Origin)).Should().BeEmpty();
        decoder.Decode(RawEventBuilder.WithoutPlayer(RawEventBuilder.Origin)).Should().BeEmpty();
        var unknown = EventFixtures.Load("hero-created.json");
        unknown.EnvelopeVersion = 99;
        decoder
            .Decode(RawEventBuilder.FromEnvelope(unknown, RawEventBuilder.Origin))
            .Should()
            .BeEmpty();
        var valid = EventFixtures.Load("hero-created.json");
        decoder
            .Decode(
                RawEventBuilder.FromEnvelope(valid, RawEventBuilder.Origin) with
                {
                    ParseStatus = "InvalidOrUnknown",
                }
            )
            .Should()
            .BeEmpty();
    }

    [Fact]
    public void Decode_ARunStartedByOneHero_CountsAsSolo()
    {
        var message = EventFixtures.Load("run-started.json");
        while (message.DungeonRunStarted.Participants.Count > 1)
        {
            message.DungeonRunStarted.Participants.RemoveAt(1);
        }

        GameEventContract.Validate(message).Should().BeEmpty();
        var actions = decoder.Decode(RawEventBuilder.FromEnvelope(message, RawEventBuilder.Origin));

        var delta = Leaderboard.Domain.Services.PlayerActionAggregator.Aggregate(actions);

        delta
            .HeroCounters.Should()
            .ContainSingle(counter => counter.Key == HeroCounterDefinition.RunsSolo)
            .Which.Count.Should()
            .Be(1);
        delta
            .HeroCounters.Should()
            .NotContain(counter => counter.Key == HeroCounterDefinition.RunsInParty);
    }

    [Fact]
    public void Decode_OnlyARunStartCarriesAPartySize()
    {
        var ended = EventFixtures.Load("run-ended-won.json");
        var actions = decoder.Decode(RawEventBuilder.FromEnvelope(ended, RawEventBuilder.Origin));

        actions.Should().OnlyContain(action => action.PartySize == 0);
        var delta = Leaderboard.Domain.Services.PlayerActionAggregator.Aggregate(actions);
        delta
            .HeroCounters.Should()
            .NotContain(counter =>
                counter.Key == HeroCounterDefinition.RunsInParty
                || counter.Key == HeroCounterDefinition.RunsSolo
            );
    }
}
