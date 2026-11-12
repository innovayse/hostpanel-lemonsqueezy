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

    /// <summary>
    /// Every failure of the store is raised as a store failure that names only the type of the original exception.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AStoreThatFails_IsRaisedAsAStoreFailureWithoutItsText()
    {
        var store = new FakePluginStore { FailWrites = true };
        var orders = new LemonSqueezyOrderStore(store);

        var failure = await Assert.ThrowsAsync<LemonSqueezyStoreException>(
            () => orders.RecordAsync(Number, "1234", false, CancellationToken.None));

        Assert.Equal("InvalidOperationException", failure.CauseType);
        Assert.DoesNotContain("SECRET-STORE-DETAIL", failure.ToString(), StringComparison.Ordinal);
        Assert.Null(failure.InnerException);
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
}
