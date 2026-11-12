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
/// full keeps its entry for <see cref="FinishedLifetime"/>, because the host may retry the last refund after its answer
/// was lost and must get the same reference; then the entry expires and frees its key. The entry of an order that can
/// still be refunded never expires, and the host caps the plugin at <see cref="PluginStoreLimits.MaxKeys"/> keys, so
/// the throughput limit of this design is about that many orders that are paid and not yet refunded in full. A write
/// beyond the cap is raised as a <see cref="LemonSqueezyStoreException"/>. The first record of an order is written
/// only if the key is still free when the host's store offers that (<see cref="IPluginStoreAdvanced"/>), so two
/// webhooks for one order cannot both record it. On a host without it the plain store is used, and the check and the
/// write are two steps.
/// </remarks>
internal sealed class LemonSqueezyOrderStore
{
    /// <summary>
    /// How long the entry of an order refunded in full is kept: as long as the host's store allows, so a late retry of
    /// the last refund still finds the order.
    /// </summary>
    public static readonly TimeSpan FinishedLifetime = PluginStoreLimits.MaxTimeToLive;

    /// <summary>The plugin's own store.</summary>
    private readonly IPluginStore _store;

    /// <summary>
    /// The same store when the host offers expiry and a conditional write, otherwise <see langword="null"/>.
    /// </summary>
    private readonly IPluginStoreAdvanced? _advanced;

    /// <summary>Initializes the order store.</summary>
    /// <param name="store">The plugin's own store, which the host provides to a plugin that asks for it.</param>
    public LemonSqueezyOrderStore(IPluginStore store)
    {
        _store = store;
        _advanced = store as IPluginStoreAdvanced;
    }

    /// <summary>Finds the record kept for an order number.</summary>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The record, or <see langword="null"/> when none is recorded or the entry cannot be read.</returns>
    public async Task<LemonSqueezyOrderRecord?> FindAsync(string orderNumber, CancellationToken ct)
    {
        var stored = await _store.GetAsync(LemonSqueezyOrderLink.StoreKey(orderNumber), ct);
        return LemonSqueezyOrderRecords.Read(stored);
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
    /// <param name="finished">
    /// Whether the order is refunded in full, so its entry is written to expire after <see cref="FinishedLifetime"/>.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>How the attempt ended.</returns>
    /// <exception cref="LemonSqueezyStoreException">The store is full.</exception>
    public async Task<LemonSqueezyRecordOutcome> RecordAsync(
        string orderNumber, string orderId, bool replace, bool finished, CancellationToken ct)
    {
        var lifetime = finished ? FinishedLifetime : (TimeSpan?)null;
        var existing = await FindAsync(orderNumber, ct);
        if (existing is null)
        {
            var record = new LemonSqueezyOrderRecord(orderId, null);
            if (await WriteAsync(orderNumber, record, lifetime, true, ct))
            {
                return LemonSqueezyRecordOutcome.Recorded;
            }

            // Another delivery recorded an order between the read and the write; decide against what it wrote.
            existing = await FindAsync(orderNumber, ct);
        }

        if (existing is not null && string.Equals(existing.OrderId, orderId, StringComparison.Ordinal))
        {
            if (finished)
            {
                await FinishAsync(orderNumber, existing, ct);
            }

            return LemonSqueezyRecordOutcome.AlreadyRecorded;
        }

        if (existing is not null && (existing.Refund is not null || !(replace && IsLater(orderId, existing.OrderId))))
        {
            return LemonSqueezyRecordOutcome.KeptOther;
        }

        await WriteAsync(orderNumber, new LemonSqueezyOrderRecord(orderId, null), lifetime, false, ct);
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
    /// <returns>The record as it was written, with the journal.</returns>
    /// <exception cref="LemonSqueezyStoreException">The store is full.</exception>
    public async Task<LemonSqueezyOrderRecord> StartRefundAsync(
        string orderNumber,
        LemonSqueezyOrderRecord record,
        string refundId,
        long amountMinor,
        long expectedTotalMinor,
        CancellationToken ct)
    {
        var refund = new LemonSqueezyRefundStart(
            LemonSqueezyOrderRecords.RefundKey(refundId), amountMinor, expectedTotalMinor);
        var started = record with { Refund = refund };
        await WriteAsync(orderNumber, started, null, false, ct);
        return started;
    }

    /// <summary>
    /// Makes the entry of an order refunded in full expire after <see cref="FinishedLifetime"/>, keeping what it
    /// holds.
    /// </summary>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="record">The record as it stands.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the entry is written.</returns>
    /// <exception cref="LemonSqueezyStoreException">The store is full.</exception>
    public Task FinishAsync(string orderNumber, LemonSqueezyOrderRecord record, CancellationToken ct)
    {
        return WriteAsync(orderNumber, record, FinishedLifetime, false, ct);
    }

    /// <summary>Clears the journal of a refund that Lemon Squeezy refused, so a retry may send it.</summary>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="record">The record as it was read.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the journal is cleared.</returns>
    /// <exception cref="LemonSqueezyStoreException">The store is full.</exception>
    public Task ClearRefundAsync(string orderNumber, LemonSqueezyOrderRecord record, CancellationToken ct)
    {
        return WriteAsync(orderNumber, record with { Refund = null }, null, false, ct);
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
        if (!string.Equals(existing?.OrderId, orderId, StringComparison.Ordinal))
        {
            return false;
        }

        return await _store.RemoveAsync(LemonSqueezyOrderLink.StoreKey(orderNumber), ct);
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
    /// <param name="lifetime">
    /// How long the entry lives, or <see langword="null"/> for an entry that does not expire. A host without
    /// <see cref="IPluginStoreAdvanced"/> keeps the entry for good.
    /// </param>
    /// <param name="onlyIfAbsent">
    /// Whether the entry is written only when the key is free, which the caller has just read; a host without
    /// <see cref="IPluginStoreAdvanced"/> writes it anyway.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <see langword="false"/> when <paramref name="onlyIfAbsent"/> was asked for and the key was taken, otherwise
    /// <see langword="true"/>.
    /// </returns>
    /// <exception cref="LemonSqueezyStoreException">The store holds the most keys it may.</exception>
    private async Task<bool> WriteAsync(
        string orderNumber,
        LemonSqueezyOrderRecord record,
        TimeSpan? lifetime,
        bool onlyIfAbsent,
        CancellationToken ct)
    {
        var key = LemonSqueezyOrderLink.StoreKey(orderNumber);
        var value = LemonSqueezyOrderRecords.Write(record);
        try
        {
            if (_advanced is not null && onlyIfAbsent)
            {
                return await _advanced.SetIfAbsentAsync(key, value, lifetime, ct);
            }

            if (_advanced is not null && lifetime is { } timeToLive)
            {
                await _advanced.SetAsync(key, value, timeToLive, ct);
            }
            else
            {
                await _store.SetAsync(key, value, ct);
            }

            return true;
        }
        catch (PluginStoreQuotaException)
        {
            throw new LemonSqueezyStoreException();
        }
    }
}
