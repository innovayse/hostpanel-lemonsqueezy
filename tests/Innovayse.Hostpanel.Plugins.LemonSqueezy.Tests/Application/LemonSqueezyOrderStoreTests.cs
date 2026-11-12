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
        Assert.Equal("1234", await orders.FindAsync(Number, CancellationToken.None));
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
