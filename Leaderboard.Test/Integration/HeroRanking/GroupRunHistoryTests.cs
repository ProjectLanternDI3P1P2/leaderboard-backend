using System.Net;
using System.Net.Http.Json;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.ValueObjects;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Leaderboard.Test.Warehouse;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

/// <summary>A group run is told from a solo one, in the counters and in the history (ADR-GLOB-015).</summary>
public class GroupRunHistoryTests
{
    [Fact]
    public async Task Counters_and_history_tell_a_group_run_from_a_solo_one()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await using var db = harness.CreateDbContext();
        var ari = Guid.NewGuid();
        var bo = Guid.NewGuid();
        var duo = (Run: Guid.NewGuid(), Session: Guid.NewGuid());
        var alone = (Run: Guid.NewGuid(), Session: Guid.NewGuid());
        var events = new List<RawEvent>
        {
            XpAwarded(Ari, ari.ToString(), 100, Origin),
            XpAwarded(Bo, bo.ToString(), 100, Origin),
            Start(duo, Origin.AddMinutes(1), (Ari, ari), (Bo, bo)),
            End(duo, Origin.AddMinutes(2), (Ari, ari), (Bo, bo)),
            Start(alone, Origin.AddMinutes(3), (Ari, ari)),
            End(alone, Origin.AddMinutes(4), (Ari, ari)),
        };
        await harness.RawEventStore.AppendAsync(events, token);
        await harness.StartAsync(token);
        await harness.RunAsync(5, token);
        // Bo's player has a public handle; Ari's teammates are shown by it.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE warehouse_hero_rankings SET public_handle = 'bo-22222222', hero_name = 'Brann' WHERE hero_id = {bo.ToString()}",
            token
        );

        var counters = db.HeroDungeonStatistics.AsNoTracking().ToList();
        Assert.Equal(1, counters.Single(c => c.HeroId == ari.ToString()).RunsInParty);
        Assert.Equal(1, counters.Single(c => c.HeroId == ari.ToString()).RunsSolo);
        Assert.Equal(1, counters.Single(c => c.HeroId == bo.ToString()).RunsInParty);
        Assert.Equal(0, counters.Single(c => c.HeroId == bo.ToString()).RunsSolo);

        using var handler = new Handler(ari);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://player") };
        var queries = new HeroRankingQueries(db, profiles: new PlayerHeroProfilesClient(http));
        var request = new ProfileRequest(Ari, null, null, 1);

        var all = (await queries.GetProfileAsync(request, token)).Profile!;
        Assert.Equal(2, all.TotalCount);
        var group = all.Runs.Single(run => run.PartySize == 2);
        var teammate = Assert.Single(group.Teammates);
        Assert.Equal(new RunTeammate(bo.ToString(), "Brann", "bo-22222222"), teammate);
        var solo = all.Runs.Single(run => run.PartySize == 1);
        Assert.Empty(solo.Teammates);

        var onlyGroups = (
            await queries.GetProfileAsync(request with { Party = "group" }, token)
        ).Profile!;
        Assert.Equal(1, onlyGroups.TotalCount);
        Assert.Equal(2, Assert.Single(onlyGroups.Runs).PartySize);
        var onlySolo = (
            await queries.GetProfileAsync(request with { Party = "solo" }, token)
        ).Profile!;
        Assert.Equal(1, onlySolo.TotalCount);
        Assert.Equal(1, Assert.Single(onlySolo.Runs).PartySize);
    }

    [Fact]
    public async Task A_teammate_without_a_public_handle_is_not_named()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await using var db = harness.CreateDbContext();
        var ari = Guid.NewGuid();
        var bo = Guid.NewGuid();
        var duo = (Run: Guid.NewGuid(), Session: Guid.NewGuid());
        await harness.RawEventStore.AppendAsync(
            [
                XpAwarded(Ari, ari.ToString(), 100, Origin),
                XpAwarded(Bo, bo.ToString(), 100, Origin),
                Start(duo, Origin.AddMinutes(1), (Ari, ari), (Bo, bo)),
                End(duo, Origin.AddMinutes(2), (Ari, ari), (Bo, bo)),
            ],
            token
        );
        await harness.StartAsync(token);
        await harness.RunAsync(5, token);

        using var handler = new Handler(ari);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://player") };
        var queries = new HeroRankingQueries(db, profiles: new PlayerHeroProfilesClient(http));

        var run = Assert.Single(
            (await queries.GetProfileAsync(new ProfileRequest(Ari, null, null, 1), token))
                .Profile!
                .Runs
        );

        Assert.Equal(2, run.PartySize);
        Assert.Empty(run.Teammates);
    }

    private static RawEvent Start(
        (Guid Run, Guid Session) run,
        DateTimeOffset at,
        params (string Player, Guid Hero)[] heroes
    )
    {
        var message = EventFixtures.Load("run-started.json");
        message.MessageId = Guid.NewGuid().ToString();
        message.OccurredAt = Timestamp.FromDateTimeOffset(at);
        message.DungeonRunStarted.DungeonId = run.Run.ToString();
        message.DungeonRunStarted.GameSessionId = run.Session.ToString();
        message.DungeonRunStarted.Participants.Clear();
        foreach ((string player, Guid hero) in heroes)
            message.DungeonRunStarted.Participants.Add(
                new Actor { PlayerId = player, HeroId = hero.ToString() }
            );
        return FromEnvelope(message, at);
    }

    private static RawEvent End(
        (Guid Run, Guid Session) run,
        DateTimeOffset at,
        params (string Player, Guid Hero)[] heroes
    )
    {
        var message = EventFixtures.Load("run-ended-lost.json");
        message.MessageId = Guid.NewGuid().ToString();
        message.OccurredAt = Timestamp.FromDateTimeOffset(at);
        message.DungeonRunEnded.DungeonId = run.Run.ToString();
        message.DungeonRunEnded.GameSessionId = run.Session.ToString();
        message.DungeonRunEnded.FinalFloorNumber = 2;
        message.DungeonRunEnded.Participants.Clear();
        foreach ((string player, Guid hero) in heroes)
            message.DungeonRunEnded.Participants.Add(
                new Actor { PlayerId = player, HeroId = hero.ToString() }
            );
        return FromEnvelope(message, at);
    }

    private sealed class Handler(Guid hero) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken token
        ) =>
            Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(
                        new PublicPlayer(
                            Guid.Parse(Ari),
                            "Ari",
                            "ari-11111111",
                            1,
                            [new(hero, "A", "Mage", 2)],
                            new PublicCounters(1)
                        )
                    ),
                }
            );
    }
}
