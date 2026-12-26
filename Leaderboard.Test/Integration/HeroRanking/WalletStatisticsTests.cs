using System.Text.Json;
using System.Text.Json.Serialization;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class WalletStatisticsTests
{
    private static readonly JsonSerializerOptions RecordOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private sealed class Ledger(Guid owner, string ownerKind = "player", bool typed = false)
    {
        public Guid WalletId { get; } = Guid.NewGuid();

        public RawEvent Entry(
            int seq,
            string kind,
            string source,
            long delta,
            long balance,
            long held = 0,
            Guid? transaction = null,
            Guid? reversal = null
        )
        {
            var id = transaction ?? Guid.NewGuid();
            var message = EventFixtures.Load("rewards-wallet-entry-posted.json");
            message.MessageId = Guid.NewGuid().ToString();
            message.TransactionId = id.ToString();
            message.CorrelationId = WalletId.ToString();
            message.OccurredAt = Timestamp.FromDateTimeOffset(Origin.AddSeconds(seq));
            var record = JsonSerializer.Serialize(
                new
                {
                    @event = "R11",
                    wallet_id = WalletId,
                    owner_kind = ownerKind,
                    owner_id = owner,
                    transaction_id = id,
                    ledger_seq = seq,
                    currency = "gold",
                    scale = 2,
                    kind,
                    status = "posted",
                    transaction_source = source,
                    delta_minor = delta,
                    balance_after_minor = balance,
                    held_after_minor = held,
                    reversal_of = reversal,
                },
                RecordOptions
            );
            if (typed)
                message.TypedContext = CollectionRecords.ReadContext(record);
            else
                message.ContextRecord.RecordJson = record;
            Assert.Empty(GameEventContract.Validate(message));
            return FromEnvelope(message, Origin.AddMinutes(1));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Owner_gets_exact_minor_units_and_only_final_gameplay_income_and_spending(
        bool typed
    )
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var owner = Guid.Parse(Ari);
        var wallet = new Ledger(owner, typed: typed);
        var reversedCredit = Guid.NewGuid();
        var reversedDebit = Guid.NewGuid();
        var grant = Guid.NewGuid();
        var legacy = EventFixtures.Load("gold-player-wallet.json");
        legacy.GoldEarned.Actor.PlayerId = Ari;
        legacy.GoldEarned.Amount = 1;
        legacy.GoldEarned.PlayerWalletId = wallet.WalletId.ToString();
        legacy.GoldEarned.GoldTransactionId = grant.ToString();

        // The same business transaction can arrive twice under different
        // delivery IDs and once more through the historical GoldEarned route.
        await AdvancedEvidenceTests.PublishAsync(
            harness,
            wallet.Entry(1, "opening", "opening", 0, 1000),
            wallet.Entry(2, "hold", "reservation", 0, 1000, 250),
            wallet.Entry(3, "release", "reservation", 0, 1000),
            wallet.Entry(4, "credit", "gameplay", 1100, 2100),
            wallet.Entry(5, "debit", "purchase", -200, 1900),
            wallet.Entry(6, "credit", "transfer", 500, 2400),
            wallet.Entry(7, "debit", "transfer", -50, 2350),
            wallet.Entry(8, "credit", "gameplay", 1800, 4150, transaction: reversedCredit),
            wallet.Entry(9, "reversal", "reversal", -1800, 2350, reversal: reversedCredit),
            wallet.Entry(10, "debit", "consumption", -150, 2200, transaction: reversedDebit),
            wallet.Entry(11, "reversal", "reversal", 150, 2350, reversal: reversedDebit),
            wallet.Entry(12, "credit", "unknown", 30, 2380),
            wallet.Entry(13, "credit", "gameplay", 100, 2480, transaction: grant),
            wallet.Entry(14, "hold", "reservation", 0, 2480, 120),
            wallet.Entry(13, "credit", "gameplay", 100, 2480, transaction: grant),
            FromEnvelope(legacy, Origin.AddMinutes(2))
        );

        await using var db = harness.CreateDbContext();
        var queries = new HeroRankingQueries(db);
        var actual = Assert.Single(await queries.GetWalletStatisticsAsync(owner, token));
        var explorer = await queries.GetExplorerAsync(new(owner, Guid.NewGuid(), 15), token);
        var gold = explorer
            .Items.Where(i => i.Scope == "wallet")
            .ToDictionary(i => i.Key, i => Assert.Single(i.Values));
        Assert.Equal("12.00", gold["gold_earned"].Value);
        Assert.Equal("Wallet 1 · unclassified", gold["gold_by_source"].Label);
        Assert.Equal("23.60", gold["gold_balance"].Value);
        Assert.Equal("2.00", gold["gold_spent"].Value);
        Assert.Equal("11.00", gold["largest_gold_gain"].Value);
        Assert.Equal("41.50", gold["peak_gold_balance"].Value);
        // A reversal cancels the credit for income and largest gain. The gross
        // peak is still a balance that was genuinely observed before reversal.
        Assert.Equal(
            new WalletStatistics(
                "gold",
                2,
                Origin.AddSeconds(1),
                14,
                "1200",
                "200",
                "2360",
                "1100",
                "4150",
                wallet.WalletId.ToString()
            ),
            actual
        );
        Assert.Equal(
            "unclassified:1200",
            await db
                .Database.SqlQuery<string>(
                    $"""
                    SELECT source || ':' || gold_by_source::text AS "Value"
                    FROM warehouse_wallet_sources WHERE wallet_id={wallet.WalletId.ToString()}
                    """
                )
                .SingleAsync(token)
        );
        Assert.False(
            await db
                .Database.SqlQueryRaw<bool>(
                    """
                    SELECT EXISTS(SELECT FROM warehouse_action_facts WHERE action_type='rewards.wallet-entry-posted') AS "Value"
                    """
                )
                .SingleAsync(token)
        );
    }

    [Fact]
    public async Task A_missing_entry_affects_only_its_wallet_and_a_late_delivery_restores_it()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var first = Guid.Parse(Ari);
        var second = Guid.Parse(Bo);
        var broken = new Ledger(first);
        var intact = new Ledger(second);
        var hero = new Ledger(first, "hero");
        const long largeBalance = 9_007_199_254_740_993L;
        await AdvancedEvidenceTests.PublishAsync(
            harness,
            broken.Entry(3, "debit", "purchase", -200, 1100),
            broken.Entry(1, "opening", "opening", 0, 1000),
            intact.Entry(1, "opening", "opening", 0, largeBalance),
            hero.Entry(1, "opening", "opening", 0, 999)
        );
        await using var db = harness.CreateDbContext();
        var queries = new HeroRankingQueries(db);
        Assert.Empty(await queries.GetWalletStatisticsAsync(first, token));
        var independent = Assert.Single(await queries.GetWalletStatisticsAsync(second, token));
        Assert.Equal("9007199254740993", independent.GoldBalance);
        Assert.Equal("0", independent.GoldEarned);

        await harness.RawEventStore.AppendAsync(
            [broken.Entry(2, "credit", "gameplay", 300, 1300)],
            token
        );
        db.WarehouseRebuilds.Add(WarehouseRebuild.Request(Origin.AddDays(31)));
        await db.SaveChangesAsync(token);
        await harness.RunAsync(2, token);

        var restored = Assert.Single(await queries.GetWalletStatisticsAsync(first, token));
        Assert.Equal("1100", restored.GoldBalance);
        Assert.Equal("300", restored.GoldEarned);
        Assert.Equal("200", restored.GoldSpent);
        Assert.Equal(
            independent,
            Assert.Single(await queries.GetWalletStatisticsAsync(second, token))
        );
        Assert.Empty(await queries.GetWalletStatisticsAsync(Guid.Parse(Cy), token));
    }

    [Fact]
    public async Task Conflicting_amounts_for_one_transaction_or_an_inconsistent_balance_prevent_publication()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var owner = Guid.Parse(Ari);
        var conflict = new Ledger(owner);
        var inconsistent = new Ledger(owner);
        var entry = Guid.NewGuid();
        await AdvancedEvidenceTests.PublishAsync(
            harness,
            conflict.Entry(1, "opening", "opening", 0, 500),
            conflict.Entry(2, "credit", "gameplay", 50, 550, transaction: entry),
            conflict.Entry(2, "credit", "gameplay", 60, 560, transaction: entry),
            inconsistent.Entry(1, "opening", "opening", 0, 100),
            inconsistent.Entry(2, "credit", "gameplay", 10, 999)
        );
        await using var db = harness.CreateDbContext();
        Assert.Empty(await new HeroRankingQueries(db).GetWalletStatisticsAsync(owner, token));
    }

    [Fact]
    public async Task Reversals_can_target_a_legacy_entry_but_never_a_later_or_foreign_entry()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var owner = Guid.Parse(Ari);
        var legacy = new Ledger(owner);
        var future = new Ledger(owner);
        var foreign = new Ledger(owner);
        var grant = Guid.NewGuid();
        await AdvancedEvidenceTests.PublishAsync(
            harness,
            legacy.Entry(1, "opening", "opening", 0, 100),
            legacy.Entry(2, "reversal", "reversal", -20, 80, reversal: Guid.NewGuid()),
            future.Entry(1, "opening", "opening", 0, 100),
            future.Entry(2, "reversal", "reversal", -20, 80, reversal: grant),
            future.Entry(3, "credit", "gameplay", 20, 100, transaction: grant),
            foreign.Entry(1, "opening", "opening", 0, 100),
            foreign.Entry(2, "reversal", "reversal", -20, 80, reversal: grant)
        );
        await using var db = harness.CreateDbContext();
        var result = Assert.Single(
            await new HeroRankingQueries(db).GetWalletStatisticsAsync(owner, token)
        );
        Assert.Equal("80", result.GoldBalance);
        Assert.Equal("0", result.GoldEarned);
    }
}
