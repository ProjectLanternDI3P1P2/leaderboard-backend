using System.Net;
using System.Net.Http.Json;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Infrastructure.Persistence.Warehouse;
using Leaderboard.Infrastructure.Warehouse;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Leaderboard.Test.Warehouse;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public class PlayerProfileTests
{
    [Fact]
    public async Task Renaming_a_hero_refreshes_the_ranking_once_without_new_game_events()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        string heroId = Guid.NewGuid().ToString();
        using var profiles = new SeededHeroProfiles(heroId);
        using var http = new HttpClient(profiles) { BaseAddress = new Uri("http://player") };
        var player = new PlayerHeroProfilesClient(http);
        await harness.RawEventStore.AppendAsync([XpAwarded(Ari, heroId, 1000, Origin)], token);
        await harness.StartAsync(token);
        await harness.RunAsync(1, token, heroProfiles: player);

        await using var db = harness.CreateDbContext();
        var queries = new HeroRankingQueries(db);
        Task<PublicHeroRanking> SearchAsync(string name) =>
            queries.GetPublicAsync(null, "all-time", name, "total-xp", 1, 50, token);
        var original = Assert.Single((await SearchAsync("Fenn")).Entries);
        var scheduler = new WarehouseRebuildScheduler(db, harness.RawEventStore, player);
        var tick = (await db.WarehouseState.AsNoTracking().SingleAsync(token))
            .ConsolidatedUntil!
            .Value;

        profiles.HeroName = "Maelle";
        await scheduler.ScheduleIfNeededAsync(tick, TimeSpan.Zero, token);
        await harness.RunAsync(1, token, heroProfiles: player);

        var renamed = Assert.Single((await SearchAsync("Maelle")).Entries);
        Assert.Equal(heroId, renamed.HeroId);
        Assert.Equal("Maelle", renamed.HeroName);
        Assert.Equal(original.Rank, renamed.Rank);
        Assert.Equal(original.TotalXp, renamed.TotalXp);
        Assert.Empty((await SearchAsync("Fenn")).Entries);
        await scheduler.ScheduleIfNeededAsync(tick, TimeSpan.Zero, token);
        Assert.Equal(2, await db.WarehouseRebuilds.CountAsync(token));
    }

    [Fact]
    public async Task History_pages_all_published_runs_and_sums_only_the_heroes_own_credits()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await using var db = harness.CreateDbContext();
        var hero = Guid.NewGuid();
        var other = Guid.NewGuid();
        var events = new List<RawEvent>
        {
            XpAwarded(Ari, hero.ToString(), 610, Origin),
            XpAwarded(Bo, Guid.NewGuid().ToString(), 100000, Origin),
        };
        for (int i = 0; i < 21; i++)
        {
            var end = EventFixtures.Load("run-ended-lost.json");
            var run = Guid.NewGuid();
            var session = Guid.NewGuid();
            end.MessageId = Guid.NewGuid().ToString();
            end.OccurredAt = Timestamp.FromDateTimeOffset(Origin.AddMinutes(i));
            end.DungeonRunEnded.DungeonId = run.ToString();
            end.DungeonRunEnded.GameSessionId = session.ToString();
            end.DungeonRunEnded.FinalFloorNumber = 3;
            end.DungeonRunEnded.Participants.Clear();
            end.DungeonRunEnded.Participants.Add(
                new Actor { HeroId = hero.ToString(), PlayerId = Ari }
            );
            if (i == 20)
            {
                end.DungeonRunEnded.Outcome = RunOutcome.Abandoned;
                foreach (var (id, amount) in new[] { (hero, 120), (hero, 490), (other, 600) })
                    db.HeroXpAwards.Add(
                        new HeroXpAward
                        {
                            Id = Guid.NewGuid(),
                            PlayerId = Guid.Parse(Ari),
                            CombatId = Guid.NewGuid(),
                            HeroId = id,
                            Amount = amount,
                            SessionId = session,
                            RunId = run,
                            OccurredAt = Origin,
                        }
                    );
                events.Add(FromEnvelope(end, Origin.AddMinutes(22)));
            }
            events.Add(FromEnvelope(end, Origin.AddMinutes(i)));
        }
        await db.SaveChangesAsync(token);
        await harness.RawEventStore.AppendAsync(events, token);
        await harness.StartAsync(token);
        await harness.RunAsync(5, token);
        using var handler = new ProfileHandler(hero, other);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://player") };
        var queries = new HeroRankingQueries(db, profiles: new PlayerHeroProfilesClient(http));
        var request = new ProfileRequest(Ari, null, null, 1);
        var first = (await queries.GetProfileAsync(request, token)).Profile!;
        var byHandle = await queries.GetProfileAsync(
            request with
            {
                PlayerId = "ARI-11111111",
            },
            token
        );
        Assert.Equal("ari-11111111", byHandle.Profile!.ProfileRef);
        Assert.Equal(first.Runs, byHandle.Profile.Runs);
        Assert.Equal(21, first.TotalCount);
        Assert.Equal(20, first.Runs.Count);
        Assert.Equal(2, first.Heroes[0].Rank);
        Assert.Equal(21, first.Heroes[0].Runs);
        Assert.Null(first.Heroes[1].Rank);
        Assert.Equal(
            new HeroRun("abandoned", hero.ToString(), 3, 610, Origin.AddMinutes(20)),
            first.Runs[0]
        );
        var detail = await queries.GetDetailAsync(hero.ToString(), token);
        Assert.Equal(first.Runs.Take(4), detail!.LastRuns);
        Assert.Equal(3, detail.DeepestFloor);
        var last = (await queries.GetProfileAsync(request with { Page = 2 }, token)).Profile!;
        Assert.Equal(Origin, Assert.Single(last.Runs).EndedAt);
        var filtered = (
            await queries.GetProfileAsync(
                request with
                {
                    Outcome = "defeat",
                    HeroId = hero.ToString(),
                },
                token
            )
        ).Profile!;
        Assert.Equal(20, filtered.TotalCount);
        Assert.All(filtered.Runs, row => Assert.Equal("defeat", row.Outcome));
        var empty = (
            await queries.GetProfileAsync(request with { HeroId = other.ToString() }, token)
        ).Profile!;
        Assert.Empty(empty.Runs);
        Assert.Equal(0, empty.TotalCount);
        Assert.Null(
            (
                await queries.GetProfileAsync(
                    request with
                    {
                        HeroId = Guid.NewGuid().ToString(),
                    },
                    token
                )
            ).Profile
        );
        handler.Status = HttpStatusCode.NotFound;
        Assert.Equal(new ProfileResult(null), await queries.GetProfileAsync(request, token));
        handler.Status = HttpStatusCode.ServiceUnavailable;
        Assert.True((await queries.GetProfileAsync(request, token)).Unavailable);
    }

    [Fact]
    public async Task Version_five_is_replayed_once_and_late_runs_extend_the_published_history()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await using var db = harness.CreateDbContext();
        var end = EventFixtures.Load("run-ended-won.json");
        var actor = end.DungeonRunEnded.Participants[0];
        await harness.RawEventStore.AppendAsync(
            [XpAwarded(actor.PlayerId, actor.HeroId, 500, Origin), FromEnvelope(end, Origin)],
            token
        );
        var cutoff = Origin.AddDays(1);
        var previous = WarehouseRebuild.Request(cutoff);
        db.WarehouseRebuilds.Add(previous);
        await db.SaveChangesAsync(token);
        await harness.RunAsync(2, token);
        await db.WarehouseRebuilds.ExecuteUpdateAsync(
            b => b.SetProperty(row => row.HeroStatisticsVersion, 5),
            token
        );
        await db.Set<WarehouseRunParticipant>()
            .ExecuteUpdateAsync(
                b => b.SetProperty(row => row.EndedAt, (DateTimeOffset?)null),
                token
            );

        var queries = new HeroRankingQueries(db);
        var scheduler = new WarehouseRebuildScheduler(db, harness.RawEventStore);
        await scheduler.ScheduleIfNeededAsync(cutoff.AddMinutes(2), TimeSpan.FromMinutes(1), token);
        await harness.RunAsync(1, token);
        var first = await queries.GetDetailAsync(actor.HeroId, token);
        Assert.Equal("victory", Assert.Single(first!.LastRuns).Outcome);
        Assert.Null(Assert.Single(first.LastRuns).PartySize);
        Assert.Null(first.NgTier);
        Assert.Null(first.ProfileRef);
        var replayId = await db
            .WarehouseState.Select(s => s.HistoryGenerationId)
            .SingleAsync(token);
        Assert.NotEqual(previous.GenerationId, replayId);

        end.MessageId = Guid.NewGuid().ToString();
        end.DungeonRunEnded.DungeonId = Guid.NewGuid().ToString();
        end.DungeonRunEnded.Outcome = RunOutcome.Abandoned;
        end.OccurredAt = Timestamp.FromDateTimeOffset(end.OccurredAt.ToDateTimeOffset().AddDays(1));
        await harness.RawEventStore.AppendAsync([FromEnvelope(end, cutoff.AddMinutes(3))], token);
        await scheduler.ScheduleIfNeededAsync(cutoff.AddMinutes(4), TimeSpan.FromMinutes(1), token);
        await harness.RunAsync(2, token);
        Assert.Equal(
            replayId,
            await db.WarehouseState.Select(s => s.HistoryGenerationId).SingleAsync(token)
        );
        var after = await queries.GetDetailAsync(actor.HeroId, token);
        Assert.Equal(["abandoned", "victory"], after!.LastRuns.Select(run => run.Outcome));
    }

    private sealed class ProfileHandler(Guid hero, Guid other) : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken token
        )
        {
            Assert.Contains(
                request.RequestUri!.AbsolutePath,
                new[]
                {
                    $"/api/player/v1/players/{Ari}/public-profile",
                    "/api/player/v1/players/by-handle/ari-11111111/public-profile",
                }
            );
            return Task.FromResult(
                new HttpResponseMessage(Status)
                {
                    Content = JsonContent.Create(
                        new PublicPlayer(
                            Guid.Parse(Ari),
                            "Ari",
                            "ari-11111111",
                            1,
                            [new(hero, "A", "Mage", 2), new(other, "B", "Warrior", 1)],
                            new PublicCounters(4)
                        )
                    ),
                }
            );
        }
    }
}
