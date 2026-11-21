using System.Globalization;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Application;

/// <summary>
/// The order store: deterministic keys per payment attempt, every value written with a time to live, written and
/// removed on their own.
/// </summary>
public sealed class LemonSqueezyOrderStoreTests
{
    /// <summary>The order number the tests record orders for.</summary>
    private const string Number = "INV-1001";

    /// <summary>The store key of <see cref="Number"/>.</summary>
    private static readonly string Key = LemonSqueezyOrderLink.StoreKey(Number);

    /// <summary>A new entry is written under the key of the number, and found again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_ANewOrder_IsWrittenAndFound()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);

        var outcome = await orders.RecordAsync(Number, "1234", false, CancellationToken.None);

        Assert.Equal(LemonSqueezyRecordOutcome.Recorded, outcome);
        Assert.Equal("1234", store.Values[Key]);
        Assert.Equal("1234", (await orders.FindAsync(Number, CancellationToken.None))?.OrderId);
        Assert.Equal("set " + Key, Assert.Single(store.Operations));
    }

    /// <summary>The same order again writes nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_TheSameOrderAgain_WritesNothing()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        await orders.RecordAsync(Number, "1234", false, CancellationToken.None);

        var outcome = await orders.RecordAsync(Number, "1234", true, CancellationToken.None);

        Assert.Equal(LemonSqueezyRecordOutcome.AlreadyRecorded, outcome);
        Assert.Equal(1, store.Writes);
    }

    /// <summary>Another order replaces the entry only when asked to; otherwise the first stays.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AnotherOrder_ReplacesOnlyWhenAskedTo()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        await orders.RecordAsync(Number, "1234", false, CancellationToken.None);

        var kept = await orders.RecordAsync(Number, "5678", false, CancellationToken.None);
        var keptValue = store.Values[Key];
        var replaced = await orders.RecordAsync(Number, "5678", true, CancellationToken.None);

        Assert.Equal(LemonSqueezyRecordOutcome.KeptOther, kept);
        Assert.Equal("1234", keptValue);
        Assert.Equal(LemonSqueezyRecordOutcome.Replaced, replaced);
        Assert.Equal("5678", store.Values[Key]);
    }

    /// <summary>
    /// A later order replaces the earlier one, but an earlier order never replaces a later one, so a delivery that is
    /// repeated late changes nothing.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AnEarlierOrderAfterALaterOne_NeverReplacesIt()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        await orders.RecordAsync(Number, "5678", true, CancellationToken.None);
        var writes = store.Writes;

        var outcome = await orders.RecordAsync(Number, "1234", true, CancellationToken.None);

        Assert.Equal(LemonSqueezyRecordOutcome.KeptOther, outcome);
        Assert.Equal("5678", store.Values[Key]);
        Assert.Equal(writes, store.Writes);
    }

    /// <summary>
    /// A later order on the same checkout, even one the caller wants to replace with, never replaces the record of an
    /// order whose refund is journalled: the journal and the order it belongs to stay.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_ALaterOrderDuringAnUnclearRefund_KeepsTheJournalAndTheOrder()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        await orders.RecordAsync(Number, "1234", false, CancellationToken.None);
        await orders.StartRefundAsync("1234", "refund-0001", 500, 500, CancellationToken.None);
        var writes = store.Writes;

        var outcome = await orders.RecordAsync(Number, "5678", true, CancellationToken.None);

        var kept = await orders.FindAsync(Number, CancellationToken.None);
        var journal = await orders.FindRefundAsync("1234", CancellationToken.None);
        Assert.Equal(LemonSqueezyRecordOutcome.KeptOther, outcome);
        Assert.Equal(writes, store.Writes);
        Assert.Equal("1234", kept?.OrderId);
        Assert.Equal(LemonSqueezyRefundJournals.RefundKey("refund-0001"), journal?.RefundKey);
    }

    /// <summary>
    /// The journal of a refund is written under the order, found again, and cleared without touching the record of the
    /// order.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task StartRefundAsync_TheJournal_IsKeptUnderTheOrderUntilItIsCleared()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        await orders.RecordAsync(Number, "1234", false, CancellationToken.None);

        await orders.StartRefundAsync("1234", "refund-0001", 500, 700, CancellationToken.None);
        var started = await orders.FindRefundAsync("1234", CancellationToken.None);
        await orders.ClearRefundAsync("1234", CancellationToken.None);
        var cleared = await orders.FindRefundAsync("1234", CancellationToken.None);

        Assert.Equal(LemonSqueezyRefundJournals.RefundKey("refund-0001"), started?.RefundKey);
        Assert.Equal(500, started?.AmountMinor);
        Assert.Equal(700, started?.ExpectedTotalMinor);
        Assert.Null(cleared);
        Assert.Equal("1234", store.Values[Key]);
    }

    /// <summary>A journal and a refund of another order never meet: each order has its own key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindRefundAsync_AnotherOrder_FindsNothing()
    {
        var orders = new LemonSqueezyOrderStore(new FakePluginStore());
        await orders.StartRefundAsync("1234", "refund-0001", 500, 500, CancellationToken.None);

        Assert.Null(await orders.FindRefundAsync("5678", CancellationToken.None));
    }

    /// <summary>A write the quota refuses is raised as the host's own quota failure and is not wrapped.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AStoreThatIsFull_IsRaisedAsTheQuotaFailure()
    {
        var orders = new LemonSqueezyOrderStore(new FakePluginStore { FailWrites = true });

        var failure = await Assert.ThrowsAsync<PluginStoreQuotaException>(
            () => orders.RecordAsync(Number, "1234", false, CancellationToken.None));

        Assert.Null(failure.InnerException);
    }

    /// <summary>
    /// The first record is written only if the key is free, so a webhook that loses the race to another one for the
    /// same order records nothing twice and answers that the order was already recorded.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_TheSameOrderRecordedByAnotherDeliveryFirst_IsAlreadyRecorded()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        store.BeforeConditionalWrite = () =>
        {
            store.BeforeConditionalWrite = null;
            store.SetAsync(Key, "1234", CancellationToken.None).GetAwaiter().GetResult();
        };

        var outcome = await orders.RecordAsync(Number, "1234", true, CancellationToken.None);

        Assert.Equal(LemonSqueezyRecordOutcome.AlreadyRecorded, outcome);
        Assert.Equal(1, store.Writes);
    }

    /// <summary>
    /// A webhook that loses the race to a delivery of another order does not overwrite it unless it may replace.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AnotherOrderRecordedByAnotherDeliveryFirst_IsKept()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        store.BeforeConditionalWrite = () =>
        {
            store.BeforeConditionalWrite = null;
            store.SetAsync(Key, "5678", CancellationToken.None).GetAwaiter().GetResult();
        };

        var outcome = await orders.RecordAsync(Number, "1234", false, CancellationToken.None);

        Assert.Equal(LemonSqueezyRecordOutcome.KeptOther, outcome);
        Assert.Equal("5678", store.Values[Key]);
    }

    /// <summary>
    /// A store that is only a plain <see cref="IPluginStore"/> belongs to a host older than the plugin's minimum, so
    /// the plugin refuses to start instead of filling the store for good.
    /// </summary>
    [Fact]
    public void Constructor_AStoreWithoutTheAdvancedStore_IsRefused()
    {
        var failure = Assert.Throws<InvalidOperationException>(
            () => new LemonSqueezyOrderStore(new PlainPluginStore(new FakePluginStore())));

        Assert.Contains("cannot expire values", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>A failure of the store that is not its quota is the host's own and is not wrapped.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AnyOtherStoreFailure_IsNotWrapped()
    {
        var orders = new LemonSqueezyOrderStore(new BrokenPluginStore());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => orders.RecordAsync(Number, "1234", false, CancellationToken.None));
    }

    /// <summary>
    /// Every record, hint and journal is written with a time to live: thirty days for an order record and a journal,
    /// two days for a checkout hint.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task EveryWrite_IsWrittenWithATimeToLive()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);

        await orders.RecordAsync(Number, "1234", false, CancellationToken.None);
        await orders.RecordAsync(Number, "5678", true, CancellationToken.None);
        await orders.StartRefundAsync("5678", "refund-0001", 500, 500, CancellationToken.None);
        await orders.RememberCheckoutAsync(Number, LemonSqueezySamples.CheckoutId, CancellationToken.None);

        Assert.Equal(3, store.Lifetimes.Count);
        Assert.Equal(PluginStoreLimits.MaxTimeToLive, store.Lifetimes[Key]);
        Assert.Equal(PluginStoreLimits.MaxTimeToLive, store.Lifetimes[LemonSqueezyRefundJournals.Key("5678")]);
        Assert.Equal(TimeSpan.FromDays(2), store.Lifetimes[LemonSqueezyOrderLink.CheckoutKey(Number)]);
    }

    /// <summary>
    /// A record and a journal are gone after the longest time the host keeps a value, and a checkout hint after two
    /// days, so the cap bounds the orders of a period and not the orders of all time.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Entries_AfterTheirTimeToLive_AreGone()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        await orders.RecordAsync(Number, "1234", false, CancellationToken.None);
        await orders.StartRefundAsync("1234", "refund-0001", 500, 500, CancellationToken.None);
        await orders.RememberCheckoutAsync(Number, LemonSqueezySamples.CheckoutId, CancellationToken.None);

        store.Elapse(TimeSpan.FromDays(2));
        var hintGone = await orders.FindCheckoutAsync(Number, CancellationToken.None);
        var recordKept = await orders.FindAsync(Number, CancellationToken.None);
        store.Elapse(PluginStoreLimits.MaxTimeToLive);

        Assert.Null(hintGone);
        Assert.Equal("1234", recordKept?.OrderId);
        Assert.Null(await orders.FindAsync(Number, CancellationToken.None));
        Assert.Null(await orders.FindRefundAsync("1234", CancellationToken.None));
        Assert.Empty(store.Values);
    }

    /// <summary>A checkout hint is found again, and a value that is not a checkout id is not.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindCheckoutAsync_AHint_IsFoundOnlyWhenItIsACheckoutId()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);

        Assert.Null(await orders.FindCheckoutAsync(Number, CancellationToken.None));
        await orders.RememberCheckoutAsync(Number, LemonSqueezySamples.CheckoutId, CancellationToken.None);
        Assert.Equal(LemonSqueezySamples.CheckoutId, await orders.FindCheckoutAsync(Number, CancellationToken.None));
        await store.SetAsync(LemonSqueezyOrderLink.CheckoutKey(Number), "not an id", CancellationToken.None);
        Assert.Null(await orders.FindCheckoutAsync(Number, CancellationToken.None));
    }

    /// <summary>An entry that cannot be read as an order id is treated as absent and written over.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindAsync_AnEntryThatIsNotAnOrderId_IsNotFoundAndIsWrittenOver()
    {
        var store = new FakePluginStore();
        await store.SetAsync(Key, "not an id", CancellationToken.None);
        var orders = new LemonSqueezyOrderStore(store);

        var found = await orders.FindAsync(Number, CancellationToken.None);
        var outcome = await orders.RecordAsync(Number, "1234", false, CancellationToken.None);

        Assert.Null(found);
        Assert.Equal(LemonSqueezyRecordOutcome.Recorded, outcome);
        Assert.Equal("1234", store.Values[Key]);
    }

    /// <summary>An order number nobody recorded finds nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindAsync_AnUnrecordedNumber_FindsNothing()
    {
        var orders = new LemonSqueezyOrderStore(new FakePluginStore());

        Assert.Null(await orders.FindAsync(Number, CancellationToken.None));
    }

    /// <summary>An entry is removed only when it names the order that is being removed.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RemoveAsync_AnEntry_IsRemovedOnlyForTheOrderItNames()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        await orders.RecordAsync(Number, "1234", false, CancellationToken.None);

        var other = await orders.RemoveAsync(Number, "5678", CancellationToken.None);
        var present = store.Values.ContainsKey(Key);
        var own = await orders.RemoveAsync(Number, "1234", CancellationToken.None);
        var again = await orders.RemoveAsync(Number, "1234", CancellationToken.None);

        Assert.False(other);
        Assert.True(present);
        Assert.True(own);
        Assert.False(again);
        Assert.Empty(store.Values);
    }

    /// <summary>Recording N orders takes N keys and removing them all leaves none: nothing is left behind.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAndRemove_ManyOrders_TakeOneKeyEachAndLeaveNoneBehind()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        var numbers = Enumerable.Range(1, 25).Select(i => "INV-" + i).ToList();

        foreach (var number in numbers)
        {
            await orders.RecordAsync(number, "100", false, CancellationToken.None);
        }

        Assert.Equal(25, store.Values.Count);
        foreach (var number in numbers)
        {
            await orders.RemoveAsync(number, "100", CancellationToken.None);
        }

        Assert.Empty(store.Values);
    }

    /// <summary>
    /// The number of keys is counted over every partition, so more keys than one listing returns count, and the
    /// order records, the checkout hints and the journals are all counted.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CountAsync_EveryKindOfKey_IsCounted()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        for (var i = 0; i < 700; i++)
        {
            await orders.RecordAsync("INV-" + i, "1234", false, CancellationToken.None);
        }

        for (var i = 0; i < 50; i++)
        {
            await orders.RememberCheckoutAsync("HINT-" + i, LemonSqueezySamples.CheckoutId, CancellationToken.None);
            var orderId = (1000 + i).ToString(CultureInfo.InvariantCulture);
            await orders.StartRefundAsync(orderId, "refund-0001", 500, 500, CancellationToken.None);
        }

        Assert.Equal(800, await orders.CountAsync(CancellationToken.None));
    }

    /// <summary>An empty store holds no keys, and a key of another prefix is not counted.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CountAsync_AnEmptyStoreOrForeignKeys_CountsNothing()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        await store.SetAsync("other:key", "1", CancellationToken.None);

        Assert.Equal(0, await orders.CountAsync(CancellationToken.None));
    }

    /// <summary>
    /// A record that an earlier release wrote with a refund in flight is never replaced by a later order, and its
    /// journal is found,
    /// so the refund is not lost at the upgrade.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_ARecordOfAnEarlierReleaseWithAJournal_IsKeptAndItsJournalIsFound()
    {
        var store = new FakePluginStore();
        var legacy = "1234;" + LemonSqueezyRefundJournals.RefundKey("refund-0001") + ";500;500";
        await store.SetAsync(Key, legacy, CancellationToken.None);
        var orders = new LemonSqueezyOrderStore(store);

        var outcome = await orders.RecordAsync(Number, "5678", true, CancellationToken.None);
        var journal = await orders.FindLegacyRefundAsync("1234", Number, CancellationToken.None);

        Assert.Equal(LemonSqueezyRecordOutcome.KeptOther, outcome);
        Assert.Equal(legacy, store.Values[Key]);
        Assert.Equal(LemonSqueezyRefundJournals.RefundKey("refund-0001"), journal?.RefundKey);
    }
}
