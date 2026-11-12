using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;

/// <summary>
/// Keeps, in the plugin's own store, which Lemon Squeezy order belongs to which payment attempt, and the journal of a
/// refund in flight. The API finds no order by checkout, so the webhook records the order id and a refund or a status
/// read looks it up again.
/// </summary>
/// <remarks>
/// There is one key per payment attempt, derived from the host's order number (<see cref="LemonSqueezyOrderLink"/>),
/// holding the order id and, while a refund is in flight, the refund id and amount
/// (<see cref="LemonSqueezyOrderRecords"/>). Writing an entry reads and changes that one key only, and no key lists the
/// others. An entry exists only for an order Lemon Squeezy reported, so a checkout nobody paid never uses a key. An
/// entry is removed only when no refund can follow: the order failed or was judged fraudulent. An order refunded in
/// full keeps its entry, because the host may retry the last refund after its answer was lost and must get the same
/// reference. The store has no listing and no expiry, so an entry of a paid order stays; the host caps the plugin at a
/// fixed number of keys (1000 at the time of writing), and a write beyond the cap fails. That is the throughput limit
/// of this design: about a thousand paid orders over the life of the installation, minus the keys of the other data
/// the plugin keeps (none today). Every failure of a store call is raised as a
/// <see cref="LemonSqueezyStoreException"/>. The store has no compare and set, so two writes of one key at the same
/// moment may overwrite each other.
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

    /// <summary>Finds the record kept for an order number.</summary>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The record, or <see langword="null"/> when none is recorded or the entry cannot be read.</returns>
    /// <exception cref="LemonSqueezyStoreException">The store failed.</exception>
    public async Task<LemonSqueezyOrderRecord?> FindAsync(string orderNumber, CancellationToken ct)
    {
        try
        {
            var stored = await _store.GetAsync(LemonSqueezyOrderLink.StoreKey(orderNumber), ct);
            return LemonSqueezyOrderRecords.Read(stored);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new LemonSqueezyStoreException(ex.GetType().Name);
        }
    }

    /// <summary>Records the order of an order number.</summary>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="orderId">The Lemon Squeezy order id.</param>
    /// <param name="replace">
    /// Whether an entry that names another order may be replaced. A later order for the same checkout replaces the
    /// earlier one, because the earlier order may be one that failed; an order is never replaced by an earlier one
    /// (order ids grow with time), so a delivery that is repeated late changes nothing. An entry that holds the journal
    /// of a refund is never replaced, whatever the order: the journal is the only trace of a refund that may have been
    /// made. A refund notice never replaces anything.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>How the attempt ended.</returns>
    /// <exception cref="LemonSqueezyStoreException">The store failed.</exception>
    public async Task<LemonSqueezyRecordOutcome> RecordAsync(
        string orderNumber, string orderId, bool replace, CancellationToken ct)
    {
        var existing = await FindAsync(orderNumber, ct);
        if (string.Equals(existing?.OrderId, orderId, StringComparison.Ordinal))
        {
            return LemonSqueezyRecordOutcome.AlreadyRecorded;
        }

        if (existing is not null && (existing.Refund is not null || !(replace && IsLater(orderId, existing.OrderId))))
        {
            return LemonSqueezyRecordOutcome.KeptOther;
        }

        await WriteAsync(orderNumber, new LemonSqueezyOrderRecord(orderId, null), ct);
        return existing is null ? LemonSqueezyRecordOutcome.Recorded : LemonSqueezyRecordOutcome.Replaced;
    }

    /// <summary>Writes the journal of a refund that is about to be sent, before it is sent.</summary>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="record">The record as it was read.</param>
    /// <param name="refundId">The host's refund id.</param>
    /// <param name="amountMinor">The amount of the refund in cents.</param>
    /// <param name="expectedTotalMinor">The total refunded on the order once this refund is done, in cents.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the journal is written.</returns>
    /// <exception cref="LemonSqueezyStoreException">The store failed.</exception>
    public Task StartRefundAsync(
        string orderNumber,
        LemonSqueezyOrderRecord record,
        string refundId,
        long amountMinor,
        long expectedTotalMinor,
        CancellationToken ct)
    {
        var refund = new LemonSqueezyRefundStart(
            LemonSqueezyOrderRecords.RefundKey(refundId), amountMinor, expectedTotalMinor);
        return WriteAsync(orderNumber, record with { Refund = refund }, ct);
    }

    /// <summary>Clears the journal of a refund that Lemon Squeezy refused, so a retry may send it.</summary>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="record">The record as it was read.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the journal is cleared.</returns>
    /// <exception cref="LemonSqueezyStoreException">The store failed.</exception>
    public Task ClearRefundAsync(string orderNumber, LemonSqueezyOrderRecord record, CancellationToken ct)
    {
        return WriteAsync(orderNumber, record with { Refund = null }, ct);
    }

    /// <summary>Removes the entry of an order number, but only when it names the given order.</summary>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="orderId">The Lemon Squeezy order id the entry must name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when an entry was removed.</returns>
    /// <exception cref="LemonSqueezyStoreException">The store failed.</exception>
    public async Task<bool> RemoveAsync(string orderNumber, string orderId, CancellationToken ct)
    {
        var existing = await FindAsync(orderNumber, ct);
        if (!string.Equals(existing?.OrderId, orderId, StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            return await _store.RemoveAsync(LemonSqueezyOrderLink.StoreKey(orderNumber), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new LemonSqueezyStoreException(ex.GetType().Name);
        }
    }

    /// <summary>Tells whether an order was created after another: order ids grow with time.</summary>
    /// <param name="candidate">The id of the order that wants the entry.</param>
    /// <param name="current">The id of the order the entry names.</param>
    /// <returns><see langword="true"/> when both are order ids and the candidate is the larger.</returns>
    private static bool IsLater(string candidate, string current)
    {
        return LemonSqueezyIdentifiers.ReadNumber(candidate) > LemonSqueezyIdentifiers.ReadNumber(current);
    }

    /// <summary>Writes a record under the key of an order number.</summary>
    /// <param name="orderNumber">The host's order number.</param>
    /// <param name="record">The record.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the record is written.</returns>
    /// <exception cref="LemonSqueezyStoreException">The store failed.</exception>
    private async Task WriteAsync(string orderNumber, LemonSqueezyOrderRecord record, CancellationToken ct)
    {
        try
        {
            var key = LemonSqueezyOrderLink.StoreKey(orderNumber);
            await _store.SetAsync(key, LemonSqueezyOrderRecords.Write(record), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new LemonSqueezyStoreException(ex.GetType().Name);
        }
    }
}
