using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;

/// <summary>
/// Keeps, in the plugin's own store, which Lemon Squeezy order belongs to which payment attempt. The API finds no order
/// by checkout, so the webhook records the order id and a refund or a status read looks it up again.
/// </summary>
/// <remarks>
/// There is one key per payment attempt, derived from the host's order number (<see cref="LemonSqueezyOrderLink"/>),
/// holding the order id and nothing else. Writing an entry reads and changes that one key only, and no key lists the
/// others, so there is no shared value that two deliveries could overwrite from the same read. An entry exists only for
/// an order Lemon Squeezy reported, so a checkout nobody paid never uses a key. An entry is removed when the order is
/// refunded in full, failed or judged fraudulent, which are the states it can never be paid or refunded from. The store
/// has no listing and no expiry, so an entry of a paid order that is not refunded in full stays, because a refund needs
/// it; the host caps the plugin at a fixed number of keys (1000 at the time of writing), and a write beyond the cap
/// fails. That is the throughput limit of this design: about a thousand paid orders that are not refunded in full, over
/// the life of the installation, minus the keys of the other data the plugin keeps (none today).
/// </remarks>
internal sealed class LemonSqueezyOrderStore
{
    /// <summary>The plugin's own store.</summary>
    private readonly IPluginStore _store;

    /// <summary>Initializes the order store.</summary>
    /// <param name="store">The plugin's own store, which the host provides to a plugin that asks for it.</param>
    public LemonSqueezyOrderStore(IPluginStore store)
    {
        _store = store;
    }

    /// <summary>Finds the order recorded for an order number.</summary>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order id, or <see langword="null"/> when none is recorded or the entry cannot be read.</returns>
    public async Task<string?> FindAsync(string orderNumber, CancellationToken ct)
    {
        var value = await _store.GetAsync(LemonSqueezyOrderLink.StoreKey(orderNumber), ct);
        return LemonSqueezyIdentifiers.ReadNumber(value) is null ? null : value;
    }

    /// <summary>Records the order of an order number.</summary>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="orderId">The Lemon Squeezy order id.</param>
    /// <param name="replace">
    /// Whether an entry that names another order is replaced. A new order for the same checkout replaces the earlier
    /// one, because the earlier order may be one that failed; a refund notice never replaces anything.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>How the attempt ended.</returns>
    public async Task<LemonSqueezyRecordOutcome> RecordAsync(
        string orderNumber, string orderId, bool replace, CancellationToken ct)
    {
        var existing = await FindAsync(orderNumber, ct);
        if (string.Equals(existing, orderId, StringComparison.Ordinal))
        {
            return LemonSqueezyRecordOutcome.AlreadyRecorded;
        }

        if (existing is not null && !replace)
        {
            return LemonSqueezyRecordOutcome.KeptOther;
        }

        await _store.SetAsync(LemonSqueezyOrderLink.StoreKey(orderNumber), orderId, ct);
        return existing is null ? LemonSqueezyRecordOutcome.Recorded : LemonSqueezyRecordOutcome.Replaced;
    }

    /// <summary>Removes the entry of an order number, but only when it names the given order.</summary>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="orderId">The Lemon Squeezy order id the entry must name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when an entry was removed.</returns>
    public async Task<bool> RemoveAsync(string orderNumber, string orderId, CancellationToken ct)
    {
        var existing = await FindAsync(orderNumber, ct);
        return string.Equals(existing, orderId, StringComparison.Ordinal)
            && await _store.RemoveAsync(LemonSqueezyOrderLink.StoreKey(orderNumber), ct);
    }
}
