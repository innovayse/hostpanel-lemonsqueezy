using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Application;

/// <summary>The order store: one deterministic key per payment attempt, written and removed on its own.</summary>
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
    /// A second order on the same checkout, even a later one the caller wants to replace with, never replaces a record
    /// that holds the journal of a refund: the journal and the order it belongs to stay.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_ALaterOrderDuringAnUnclearRefund_KeepsTheJournalAndTheOrder()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        await orders.RecordAsync(Number, "1234", false, CancellationToken.None);
        var recorded = await orders.FindAsync(Number, CancellationToken.None);
        await orders.StartRefundAsync(Number, recorded!, "refund-0001", 500, 500, CancellationToken.None);
        var held = store.Values[Key];
        var writes = store.Writes;

        var outcome = await orders.RecordAsync(Number, "5678", true, CancellationToken.None);

        var kept = await orders.FindAsync(Number, CancellationToken.None);
        Assert.Equal(LemonSqueezyRecordOutcome.KeptOther, outcome);
        Assert.Equal(held, store.Values[Key]);
        Assert.Equal(writes, store.Writes);
        Assert.Equal("1234", kept?.OrderId);
        Assert.Equal(LemonSqueezyOrderRecords.RefundKey("refund-0001"), kept?.Refund?.RefundKey);
    }

    /// <summary>
    /// The journal of a refund is written into the record of the order, found again, and cleared without touching the
    /// order id.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task StartRefundAsync_TheJournal_IsKeptInTheRecordUntilItIsCleared()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        await orders.RecordAsync(Number, "1234", false, CancellationToken.None);
        var recorded = await orders.FindAsync(Number, CancellationToken.None);

        await orders.StartRefundAsync(Number, recorded!, "refund-0001", 500, 500, CancellationToken.None);
        var started = await orders.FindAsync(Number, CancellationToken.None);
        await orders.ClearRefundAsync(Number, started!, CancellationToken.None);
        var cleared = await orders.FindAsync(Number, CancellationToken.None);

        Assert.Equal("1234", started?.OrderId);
        Assert.Equal(LemonSqueezyOrderRecords.RefundKey("refund-0001"), started?.Refund?.RefundKey);
        Assert.Equal(500, started?.Refund?.AmountMinor);
        Assert.Equal("1234", cleared?.OrderId);
        Assert.Null(cleared?.Refund);
        Assert.Equal("1234", store.Values[Key]);
    }

    /// <summary>A write the quota refuses is raised as the host's own quota failure and is not wrapped.</summary>
    /// <param name="advanced">Whether the host offers the advanced store.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RecordAsync_AStoreThatIsFull_IsRaisedAsTheQuotaFailure(bool advanced)
    {
        var fake = new FakePluginStore { FailWrites = true };
        var orders = new LemonSqueezyOrderStore(advanced ? fake : new PlainPluginStore(fake));

        var failure = await Assert.ThrowsAsync<PluginStoreQuotaException>(
            () => orders.RecordAsync(Number, "1234", false, CancellationToken.None));

        Assert.Null(failure.InnerException);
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

    /// <summary>On a host without the advanced store the first record is a plain write that never expires.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_OnAHostWithoutTheAdvancedStore_IsAPlainWrite()
    {
        var fake = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(new PlainPluginStore(fake));

        var first = await orders.RecordAsync(Number, "1234", false, CancellationToken.None);
        var again = await orders.RecordAsync(Number, "1234", false, CancellationToken.None);

        Assert.Equal(LemonSqueezyRecordOutcome.Recorded, first);
        Assert.Equal(LemonSqueezyRecordOutcome.AlreadyRecorded, again);
        Assert.Equal("1234", fake.Values[Key]);
        Assert.Empty(fake.Lifetimes);
    }

    /// <summary>No entry is written with a time to live, whether or not the order is refunded in full.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AnyRecord_IsWrittenWithoutATimeToLive()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);

        await orders.RecordAsync(Number, "1234", false, CancellationToken.None);
        await orders.RecordAsync(Number, "1234", false, CancellationToken.None);
        var recorded = await orders.FindAsync(Number, CancellationToken.None);
        await orders.StartRefundAsync(Number, recorded!, "refund-0001", 500, 500, CancellationToken.None);

        Assert.Empty(store.Lifetimes);
    }

    /// <summary>
    /// A record is still there after the longest time the host's store keeps a value, so a late refund notice finds
    /// the order recorded instead of recording it again, and the journal of a refund stays.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_ARepeatAfterTheLongestTimeToLive_IsAnsweredFromTheRecord()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        await orders.RecordAsync(Number, "1234", false, CancellationToken.None);
        var recorded = await orders.FindAsync(Number, CancellationToken.None);
        await orders.StartRefundAsync(Number, recorded!, "refund-0001", 500, 500, CancellationToken.None);

        store.Elapse(PluginStoreLimits.MaxTimeToLive + TimeSpan.FromDays(1));
        var outcome = await orders.RecordAsync(Number, "1234", false, CancellationToken.None);

        var kept = await orders.FindAsync(Number, CancellationToken.None);
        Assert.Equal(LemonSqueezyRecordOutcome.AlreadyRecorded, outcome);
        Assert.Equal(LemonSqueezyOrderRecords.RefundKey("refund-0001"), kept?.Refund?.RefundKey);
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

    /// <summary>The number of keys is counted over all sixteen partitions, so more keys than one listing returns
    /// count.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CountAsync_ManyOrders_CountsEveryKey()
    {
        var store = new FakePluginStore();
        var orders = new LemonSqueezyOrderStore(store);
        for (var i = 0; i < 700; i++)
        {
            await orders.RecordAsync("INV-" + i, "1234", false, CancellationToken.None);
        }

        Assert.Equal(700, await orders.CountAsync(CancellationToken.None));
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

    /// <summary>A host whose store cannot list keys gives no count, instead of a wrong one.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CountAsync_OnAHostWithoutTheAdvancedStore_IsNull()
    {
        var orders = new LemonSqueezyOrderStore(new PlainPluginStore(new FakePluginStore()));

        Assert.Null(await orders.CountAsync(CancellationToken.None));
    }
}
