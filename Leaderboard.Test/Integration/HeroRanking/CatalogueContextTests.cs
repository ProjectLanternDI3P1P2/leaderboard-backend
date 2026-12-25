using System.Text.Json;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Infrastructure.Warehouse;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Integration.HeroRanking.AdvancedEvidenceTests;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class CatalogueContextTests
{
    private static readonly string Hero = EventFixtures
        .Load("run-started.json")
        .DungeonRunStarted.Participants[0]
        .HeroId;

    private static readonly Guid Player = Guid.Parse(
        EventFixtures.Load("run-started.json").DungeonRunStarted.Participants[0].PlayerId
    );

    private static RawEvent Publication(string file, object body, DateTimeOffset? received = null)
    {
        var message = EventFixtures.Load(file);
        message.MessageId = Guid.NewGuid().ToString();
        message.ContextRecord.RecordJson = JsonSerializer.Serialize(body);
        Assert.Empty(GameEventContract.Validate(message));
        return FromEnvelope(message, received ?? Origin);
    }

    [Fact]
    public async Task Incremental_bestiary_change_preserves_the_previous_denominator_and_deduplicates_receipts()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var combat = EventFixtures.Load("combat-completed-won.json");
        await BossContributionTests.AcceptAsync(harness, combat, token);
        var monster = combat.CombatCompleted.Result.MonsterResults[0].Monster.MonsterTypeId;
        object Species(string type, bool available = true) =>
            new
            {
                monster_type_id = type,
                rank = "normal",
                eligibility = "Ordinary",
                accessible = available,
            };
        RawEvent Bestiary(int revision, object[] monsters, DateTimeOffset received) =>
            Publication(
                "combat-bestiary-published.json",
                new
                {
                    @event = "C11",
                    version = revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    valid_from = Origin.AddDays(revision == 2 ? 1 : 31),
                    monsters,
                },
                received
            );
        var initial = Bestiary(
            2,
            [Species(monster), Species(Guid.NewGuid().ToString(), false)],
            Origin
        );
        await PublishAsync(
            harness,
            FromEnvelope(combat, Origin),
            initial,
            Redelivery(initial, Origin.AddMinutes(1))
        );
        await using var db = harness.CreateDbContext();
        async Task<decimal[]> Rates() =>
            await db
                .Database.SqlQuery<decimal>(
                    $"""
                    SELECT bestiary_completion AS "Value" FROM warehouse_bestiary_collection
                    WHERE hero_id={Hero} ORDER BY valid_from
                    """
                )
                .ToArrayAsync(token);
        Assert.Equal([1m], await Rates());
        var bestiary = await new HeroRankingQueries(db).GetExplorerAsync(
            new(Player, Guid.Parse(Hero), 8, "en"),
            token
        );
        Assert.Equal(
            "v2 · 1/1",
            Assert.Single(bestiary.Items.Single(i => i.Number == 166).Values).Label
        );
        var next = Bestiary(
            3,
            [Species(monster), Species(Guid.NewGuid().ToString())],
            Origin.AddDays(32)
        );
        await harness.RawEventStore.AppendAsync(
            [next, Redelivery(initial, Origin.AddDays(32))],
            token
        );
        await new WarehouseRebuildScheduler(db, harness.RawEventStore).ScheduleIfNeededAsync(
            Origin.AddDays(33),
            TimeSpan.FromMinutes(1),
            token
        );
        await harness.RunAsync(2, token);
        Assert.Equal([1m, 0.5m], await Rates());
        Assert.Equal(
            2,
            await db
                .Database.SqlQueryRaw<int>(
                    """
                    SELECT count(*)::int AS "Value" FROM warehouse_context_events WHERE event='C11'
                    """
                )
                .SingleAsync(token)
        );
    }

    [Fact]
    public async Task Item_collection_uses_the_class_and_gear_keeps_its_original_rarity()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var item = Guid.NewGuid();
        var instance = Guid.NewGuid();
        object Equipment(
            Guid id,
            string[] classes,
            string rarity = "rare",
            int order = 3,
            bool accessible = true
        ) =>
            new
            {
                item_definition_id = id,
                class_codes = classes,
                rarity,
                rarity_order = order,
                accessible,
                category = "staff",
                effect_codes = Array.Empty<string>(),
            };
        RawEvent Release(string version, int day, params object[] items) =>
            Publication(
                "rewards-item-catalog-published.json",
                new
                {
                    @event = "R09",
                    version,
                    valid_from = Origin.AddDays(day),
                    items,
                }
            );
        var first = Release(
            "2",
            1,
            Equipment(item, ["mage"]),
            Equipment(Guid.NewGuid(), ["warrior"]),
            Equipment(Guid.NewGuid(), [], accessible: false)
        );
        var later = Release(
            "3",
            22,
            Equipment(item, ["mage"], "common", 1),
            Equipment(Guid.NewGuid(), [])
        );
        await PublishAsync(
            harness,
            later,
            first,
            Batch(
                "rewards",
                new
                {
                    @event = "R08",
                    snapshot_id = Guid.NewGuid(),
                    revision = 1,
                    complete = true,
                    catalog_version = 2,
                    class_code = "mage",
                    allowed_slots = new[] { "right_hand" },
                    slots = new[]
                    {
                        new
                        {
                            slot = "right_hand",
                            instance_id = instance,
                            definition_id = item,
                        },
                    },
                },
                new
                {
                    @event = "R02",
                    item_id = item,
                    grant_line_id = Guid.NewGuid(),
                    reward_id = Guid.NewGuid(),
                    quantity = 4,
                    grant_seq = 1,
                    rarity = "rare",
                    acquisition_kind = "loot",
                    catalog_version = 2,
                }
            )
        );
        await using var db = harness.CreateDbContext();
        var results = await db
            .Database.SqlQuery<decimal>(
                $"""
                SELECT item_collection_rate AS "Value" FROM warehouse_item_collection WHERE hero_id={Hero} ORDER BY valid_from
                """
            )
            .ToArrayAsync(token);
        var queries = new HeroRankingQueries(db);
        var collection = await queries.GetExplorerAsync(
            new(Player, Guid.Parse(Hero), 13, "fr"),
            token
        );
        var rates = collection.Items.Single(i => i.Number == 268).Values;
        Assert.Equal(
            results,
            rates.Select(r =>
                decimal.Parse(r.Value, System.Globalization.CultureInfo.InvariantCulture)
            )
        );
        var equipment = await queries.GetExplorerAsync(
            new(Player, Guid.Parse(Hero), 14, "fr"),
            token
        );
        Assert.Equal(
            "rare",
            Assert.Single(equipment.Items.Single(i => i.Number == 275).Values).Value
        );
        Assert.Equal([1m, 0.5m], results);
        Assert.Equal(
            "rare",
            await db
                .Database.SqlQuery<string>(
                    $"""
                    SELECT best_gear_rarity AS "Value" FROM warehouse_gear_rarity WHERE hero_id={Hero}
                    """
                )
                .SingleAsync(token)
        );
    }

    [Fact]
    public async Task Legacy_class_id_cannot_turn_a_partial_catalogue_into_a_complete_collection()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var actor = EventFixtures.Load("run-started.json").DungeonRunStarted.Participants[0];
        await PublishAsync(
            harness,
            HeroCreated(actor.PlayerId, Hero, Origin),
            Publication(
                "rewards-item-catalog-published.json",
                new
                {
                    @event = "R09",
                    version = "2",
                    valid_from = Origin.AddDays(1),
                    items = new[]
                    {
                        new
                        {
                            item_definition_id = Guid.NewGuid(),
                            class_codes = Array.Empty<string>(),
                            accessible = true,
                            rarity = "common",
                            rarity_order = 1,
                            category = "common",
                            effect_codes = Array.Empty<string>(),
                        },
                    },
                }
            )
        );
        await using var db = harness.CreateDbContext();
        Assert.False(
            await db
                .Database.SqlQuery<bool>(
                    $"""SELECT EXISTS(SELECT FROM warehouse_item_collection WHERE hero_id={Hero}) AS "Value" """
                )
                .SingleAsync(token)
        );
    }
}
