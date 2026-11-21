using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;

/// <summary>
/// Keeps, in the plugin's own store, which Lemon Squeezy order belongs to which payment attempt, which checkout a
/// payment attempt was created with, and the journal of a refund in flight. The API finds no order by checkout, so the
/// webhook records the order id and a status read looks it up again.
/// </summary>
/// <remarks>
/// A payment attempt has up to two keys, both derived from the host's order number
/// (<see cref="LemonSqueezyOrderLink"/>): the checkout hint, written when the payment is created and kept for
/// <see cref="CheckoutRetention"/>, and the order record, written when the webhook reports the order and kept for
/// <see cref="OrderRetention"/>. A refund has one more, the journal, kept under the order id for the same time as an
/// order record (<see cref="LemonSqueezyRefundJournals"/>). Every value expires, so the host's cap of
/// <see cref="PluginStoreLimits.MaxKeys"/> keys bounds the payment attempts of the last two days plus the paid orders
/// and refunds of the last thirty days, not the orders of all time. A write beyond the cap is raised as the host's
/// <see cref="PluginStoreQuotaException"/>. The first record of an order is written only if the key is still free, so
/// two webhooks for one order cannot both record it. An order record is removed early only when no refund can follow:
/// the order failed or was judged fraudulent. The store needs the expiry and the conditional write of
/// <see cref="IPluginStoreAdvanced"/>, which every host the plugin runs on offers.
/// </remarks>
internal sealed class LemonSqueezyOrderStore
{
    /// <summary>
    /// How long an order record and a refund journal are kept: the longest time the host's store keeps a value. The
    /// host reads a payment as paid within hours of the webhook and a refund follows within the payment's life, so
    /// nothing needs them later; an order older than this is refunded by its order id.
    /// </summary>
    public static readonly TimeSpan OrderRetention = PluginStoreLimits.MaxTimeToLive;

    /// <summary>
    /// How long a checkout hint is kept: the 24 hours a checkout lives, the hour of grace the status reader allows a
    /// late order, and a margin. After that no order can arrive for the checkout, so the hint is worth no key.
    /// </summary>
    public static readonly TimeSpan CheckoutRetention = TimeSpan.FromDays(2);

    /// <summary>The plugin's own store, with the expiry and the conditional write.</summary>
    private readonly IPluginStoreAdvanced _store;

    /// <summary>Initializes the order store.</summary>
    /// <param name="store">The plugin's own store, which the host provides to a plugin that asks for it.</param>
    /// <exception cref="InvalidOperationException">
    /// The store is only an <see cref="IPluginStore"/>: the host is older than the plugin's <c>minHostVersion</c> and
    /// cannot expire the plugin's values, so the plugin does not start instead of filling the store for good.
    /// </exception>
    public LemonSqueezyOrderStore(IPluginStore store)
    {
        _store = store as IPluginStoreAdvanced
            ?? throw new InvalidOperationException(
                "The host's plugin store cannot expire values. The Lemon Squeezy plugin needs a Hostpanel release "
                + "that provides the advanced plugin store (0.8.0 or later).");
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
    /// Whether an entry that names another order may be replaced. A later order for the same
    /// checkout replaces the earlier one, because the earlier order may be one that failed; an order is never replaced
    /// by an earlier one (order ids grow with time), so a delivery that is repeated late changes nothing. An entry of
    /// an order that holds the journal of a refund is never replaced, whatever the new order: the journal is the only
    /// trace of a refund that may have been made. A refund notice never replaces anything.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>How the attempt ended.</returns>
    /// <exception cref="PluginStoreQuotaException">The store is full.</exception>
    public async Task<LemonSqueezyRecordOutcome> RecordAsync(
        string orderNumber, string orderId, bool replace, CancellationToken ct)
    {
        var key = LemonSqueezyOrderLink.StoreKey(orderNumber);
        var value = LemonSqueezyOrderRecords.Write(new LemonSqueezyOrderRecord(orderId));
        var existing = await FindAsync(orderNumber, ct);
        if (existing is null)
        {
            if (await _store.SetIfAbsentAsync(key, value, OrderRetention, ct))
            {
                return LemonSqueezyRecordOutcome.Recorded;
            }

            // Another delivery recorded an order between the read and the write; decide against what it wrote.
            existing = await FindAsync(orderNumber, ct);
        }

        if (existing is not null && string.Equals(existing.OrderId, orderId, StringComparison.Ordinal))
        {
            return LemonSqueezyRecordOutcome.AlreadyRecorded;
        }

        if (existing is not null && !await MayReplaceAsync(existing, orderNumber, orderId, replace, ct))
        {
            return LemonSqueezyRecordOutcome.KeptOther;
        }

        await _store.SetAsync(key, value, OrderRetention, ct);
        return existing is null ? LemonSqueezyRecordOutcome.Recorded : LemonSqueezyRecordOutcome.Replaced;
    }

    /// <summary>Remembers which checkout a payment attempt was created with.</summary>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="checkoutId">The id of the checkout, which is the gateway order id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the hint is written.</returns>
    /// <exception cref="PluginStoreQuotaException">The store is full.</exception>
    public Task RememberCheckoutAsync(string orderNumber, string checkoutId, CancellationToken ct)
    {
        return _store.SetAsync(LemonSqueezyOrderLink.CheckoutKey(orderNumber), checkoutId, CheckoutRetention, ct);
    }

    /// <summary>Finds the checkout a payment attempt was created with.</summary>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The checkout id, or <see langword="null"/> when none is remembered: the hint expired, was never written, or
    /// holds something that is not a checkout id.
    /// </returns>
    public async Task<string?> FindCheckoutAsync(string orderNumber, CancellationToken ct)
    {
        var stored = await _store.GetAsync(LemonSqueezyOrderLink.CheckoutKey(orderNumber), ct);
        return LemonSqueezyIdentifiers.IsCheckoutId(stored) ? stored : null;
    }

    /// <summary>Finds the journal of the refund started last on an order.</summary>
    /// <param name="orderId">The Lemon Squeezy order id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The journal, or <see langword="null"/> when none is kept or it cannot be read.</returns>
    public async Task<LemonSqueezyRefundStart?> FindRefundAsync(string orderId, CancellationToken ct)
    {
        var stored = await _store.GetAsync(LemonSqueezyRefundJournals.Key(orderId), ct);
        return LemonSqueezyRefundJournals.Read(stored);
    }

    /// <summary>
    /// Finds the journal of a refund that earlier releases wrote inside the record of the payment attempt. It is read only so a
    /// refund that was in flight at the upgrade is not sent a second time; nothing writes it any more.
    /// </summary>
    /// <param name="orderId">The Lemon Squeezy order id.</param>
    /// <param name="orderNumber">
    /// The host's order number, already checked by <see cref="LemonSqueezyOrderLink"/>.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The journal, or <see langword="null"/> when the record holds none of that order.</returns>
    public async Task<LemonSqueezyRefundStart?> FindLegacyRefundAsync(
        string orderId, string orderNumber, CancellationToken ct)
    {
        var stored = await _store.GetAsync(LemonSqueezyOrderLink.StoreKey(orderNumber), ct);
        return LemonSqueezyRefundJournals.ReadLegacy(stored, orderId);
    }

    /// <summary>Writes the journal of a refund that is about to be sent, before it is sent.</summary>
    /// <param name="orderId">The Lemon Squeezy order id.</param>
    /// <param name="refundId">The host's refund id.</param>
    /// <param name="amountMinor">The amount of the refund in cents.</param>
    /// <param name="expectedTotalMinor">The total refunded on the order once this refund is done, in cents.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the journal is written.</returns>
    /// <exception cref="PluginStoreQuotaException">The store is full.</exception>
    public Task StartRefundAsync(
        string orderId, string refundId, long amountMinor, long expectedTotalMinor, CancellationToken ct)
    {
        var journal = new LemonSqueezyRefundStart(
            LemonSqueezyRefundJournals.RefundKey(refundId), amountMinor, expectedTotalMinor);
        return _store.SetAsync(
            LemonSqueezyRefundJournals.Key(orderId), LemonSqueezyRefundJournals.Write(journal), OrderRetention, ct);
    }

    /// <summary>Clears the journal of a refund that Lemon Squeezy refused, so a retry may send it.</summary>
    /// <param name="orderId">The Lemon Squeezy order id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the journal is cleared.</returns>
    public async Task ClearRefundAsync(string orderId, CancellationToken ct)
    {
        await _store.RemoveAsync(LemonSqueezyRefundJournals.Key(orderId), ct);
    }

    /// <summary>
    /// Counts the keys the plugin holds in its store, so the connection check can warn before the host's cap is
    /// reached. The host lists at most <see cref="PluginStoreLimits.MaxListLimit"/> keys of a prefix and has no paging,
    /// so the keys are counted one partition at a time: one first hexadecimal digit of the digest for the order
    /// records and the checkout hints, one first digit of the order id for the journals. A partition holding more than
    /// that many keys is counted as that many, which can only understate the total, and the digests spread the orders
    /// evenly.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The number of keys.</returns>
    public async Task<int> CountAsync(CancellationToken ct)
    {
        var count = 0;
        foreach (var partition in LemonSqueezyOrderLink.KeyPartitions.Concat(LemonSqueezyRefundJournals.KeyPartitions))
        {
            count += (await _store.ListKeysAsync(partition, PluginStoreLimits.MaxListLimit, ct)).Count;
        }

        return count;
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

    /// <summary>Tells whether a recorded order may be replaced by the order of a delivery.</summary>
    /// <param name="existing">The record that is kept.</param>
    /// <param name="orderNumber">The host's order number the record is kept for.</param>
    /// <param name="orderId">The id of the order the delivery carries.</param>
    /// <param name="replace">Whether the delivery may replace an entry that names another order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <see langword="true"/> when the delivery may replace, its order is the later one and no journal of a refund is
    /// kept for the recorded order.
    /// </returns>
    private async Task<bool> MayReplaceAsync(
        LemonSqueezyOrderRecord existing, string orderNumber, string orderId, bool replace, CancellationToken ct)
    {
        return replace
            && IsLater(orderId, existing.OrderId)
            && await FindRefundAsync(existing.OrderId, ct) is null
            && await FindLegacyRefundAsync(existing.OrderId, orderNumber, ct) is null;
    }
}
