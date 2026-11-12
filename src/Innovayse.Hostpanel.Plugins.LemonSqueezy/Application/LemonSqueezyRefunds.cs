using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;

/// <summary>
/// Refunds a paid order, once. Lemon Squeezy takes no idempotency key and answers a refund with the order, not with a
/// refund of its own, so a repeat is told from a new refund by the total refunded on the order: when it already reaches
/// what the host had refunded before plus this amount, the refund happened and nothing is sent. The host's refund id
/// and the amount are written to the order's record before the request, so a retry that finds the order still showing
/// the old total never sends a second request: it is raised as unclear instead. Money is moved only after the order
/// has been read from Lemon Squeezy and found to be a paid order of the configured store and mode.
/// </summary>
internal sealed class LemonSqueezyRefunds
{
    /// <summary>The calls to Lemon Squeezy.</summary>
    private readonly ILemonSqueezyApi _api;

    /// <summary>Finds the order of a checkout.</summary>
    private readonly LemonSqueezyOrderLocator _locator;

    /// <summary>The orders the webhook recorded, where the journal of a refund is kept.</summary>
    private readonly LemonSqueezyOrderStore _orders;

    /// <summary>The store, mode and currency every answer is checked against.</summary>
    private readonly LemonSqueezyEnvironment _environment;

    /// <summary>Structured logger; it never receives a key, a header or a body.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the refunds.</summary>
    /// <param name="api">The calls to Lemon Squeezy.</param>
    /// <param name="locator">Finds the order of a checkout.</param>
    /// <param name="orders">The orders the webhook recorded, where the journal of a refund is kept.</param>
    /// <param name="environment">The store, mode and currency every answer is checked against.</param>
    /// <param name="logger">Structured logger.</param>
    public LemonSqueezyRefunds(
        ILemonSqueezyApi api,
        LemonSqueezyOrderLocator locator,
        LemonSqueezyOrderStore orders,
        LemonSqueezyEnvironment environment,
        ILogger logger)
    {
        _api = api;
        _locator = locator;
        _orders = orders;
        _environment = environment;
        _logger = logger;
    }

    /// <summary>Refunds an order, or recognises that the refund was already made.</summary>
    /// <param name="instruction">
    /// The checkout, the amount and what the host has refunded already; its values are checked by the gateway.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The reference of the refund. It is made from the order and the total refunded once this refund is done, which
    /// the host repeats on a retry, so a retry gets the same reference.
    /// </returns>
    /// <exception cref="LemonSqueezyRejectedException">
    /// The checkout or the order is unknown, not recorded, not for the configured store and mode, not paid, in a
    /// currency the plugin does not charge in, without a readable amount, or would be refunded for more than it was
    /// paid, Lemon Squeezy did not confirm the refund, the refund id was used for another amount, or the refund was
    /// started earlier and its outcome is unclear.
    /// </exception>
    /// <exception cref="LemonSqueezyStoreException">The journal could not be written or cleared.</exception>
    /// <exception cref="Exception">
    /// A failure of a call to Lemon Squeezy. A refund request that timed out may still have been made, so it is raised,
    /// and the host's retry finds it through the refunded total, or is refused as unclear while the order does not
    /// show it.
    /// </exception>
    /// <remarks>
    /// The record holds at most one journal, of the last refund started. While the order does not yet show that
    /// refund (its refunded total is below the total the journal expects), a new refund with another refund id is
    /// refused as unclear, because the first may have been made and not yet shown.
    /// </remarks>
    public async Task<string> RefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        var location = await _locator.FindAsync(instruction.GatewayOrderId, ct);
        switch (location.Kind)
        {
            case LemonSqueezyLocationKind.Unknown:
                throw new LemonSqueezyRejectedException(LemonSqueezyRejection.CheckoutUnknown);
            case LemonSqueezyLocationKind.Mismatch:
                throw new LemonSqueezyRejectedException(LemonSqueezyRejection.AnswerForAnotherResource);
            case LemonSqueezyLocationKind.Located:
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(location), location.Kind, "Unknown location kind.");
        }

        if (location is not { OrderNumber: { } orderNumber, Order: { } recorded })
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.OrderNotRecorded);
        }

        var orderId = recorded.OrderId;
        var order = await _api.GetOrderAsync(orderId, ct)
            ?? throw new LemonSqueezyRejectedException(LemonSqueezyRejection.OrderUnknown);
        var (total, refunded) = RequireRefundable(order, orderId);

        // The host repeats AlreadyRefundedMinor on every retry, so the total after this refund is the same each time.
        var expected = instruction.AlreadyRefundedMinor + instruction.AmountMinor;
        var reference = LemonSqueezyRefundReferences.For(orderId, expected);
        var journal = JournalOf(recorded, instruction.RefundId);
        if (journal is not null && journal.AmountMinor != instruction.AmountMinor)
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.RefundChanged);
        }

        if (refunded >= expected)
        {
            LogRepeat(orderId, refunded, instruction.RefundId, journal is not null);
            return reference;
        }

        if (journal is not null)
        {
            // The journal says this refund was started and the order does not show it yet. It may still arrive, so it
            // is not sent again; an administrator settles it.
            _logger.LogWarning(
                "Lemon Squeezy order {OrderId} does not show refund {RefundId}, which was started earlier and may "
                + "have been made, so it is not sent again",
                orderId,
                instruction.RefundId);
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.RefundOutcomeUnclear);
        }

        if (recorded.Refund is { } other && refunded < other.ExpectedTotalMinor)
        {
            // The journal is of another refund id and the order does not show that refund yet, so it may still be on
            // its way. A second refund now could pay twice; an administrator settles the first. A journal the order
            // already shows is history and blocks nothing.
            _logger.LogWarning(
                "Lemon Squeezy order {OrderId} holds the journal of another refund that may have been made, so refund "
                + "{RefundId} is not sent",
                orderId,
                instruction.RefundId);
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.RefundOutcomeUnclear);
        }

        if (expected > total || instruction.AmountMinor > total - refunded)
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.RefundExceedsOrder);
        }

        // Written before the request: the request may be made although its answer never arrives.
        var started = await _orders.StartRefundAsync(
            orderNumber, recorded, instruction.RefundId, instruction.AmountMinor, expected, ct);
        var updated = await SendAsync(orderNumber, recorded, instruction, ct);
        if (!updated.IsFor(orderId)
            || updated.RefundedMinor is not { } after
            || after < refunded + instruction.AmountMinor)
        {
            _logger.LogWarning("Lemon Squeezy order {OrderId} did not confirm the refund", orderId);
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.RefundNotConfirmed);
        }

        if (updated.RefundedMinor >= total)
        {
            // Nothing is left to refund, so only a retry of this refund can still need the entry; let it expire.
            await _orders.FinishAsync(orderNumber, started, ct);
        }

        _logger.LogInformation(
            "Lemon Squeezy order {OrderId} refunded {Amount} for refund {RefundId}",
            orderId,
            instruction.AmountMinor,
            instruction.RefundId);
        return reference;
    }

    /// <summary>Finds the journal of a refund in the record of an order.</summary>
    /// <param name="recorded">The record.</param>
    /// <param name="refundId">The host's refund id.</param>
    /// <returns>The journal when it is the one of this refund, otherwise <see langword="null"/>.</returns>
    private static LemonSqueezyRefundStart? JournalOf(LemonSqueezyOrderRecord recorded, string refundId)
    {
        return recorded.Refund is { } started && started.RefundKey == LemonSqueezyOrderRecords.RefundKey(refundId)
            ? started
            : null;
    }

    /// <summary>
    /// Sends the refund. A refusal proves the refund was not made, so its journal is cleared and a retry may send it
    /// again; a timeout, a broken connection or a server fault proves nothing, so the journal stays.
    /// </summary>
    /// <param name="orderNumber">The host's order number.</param>
    /// <param name="recorded">The record the journal was written into.</param>
    /// <param name="instruction">The refund.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order as Lemon Squeezy reports it after the refund.</returns>
    /// <exception cref="LemonSqueezyCallException">The call failed.</exception>
    /// <exception cref="LemonSqueezyStoreException">The journal could not be cleared.</exception>
    private async Task<LemonSqueezyOrder> SendAsync(
        string orderNumber, LemonSqueezyOrderRecord recorded, RefundInstruction instruction, CancellationToken ct)
    {
        try
        {
            return await _api.RefundOrderAsync(recorded.OrderId, instruction.AmountMinor, ct);
        }
        catch (LemonSqueezyCallException ex) when (ex.ProvesNoEffect)
        {
            // Logged first: if clearing the journal fails too, neither fact is lost.
            _logger.LogWarning(
                "Lemon Squeezy refused refund {RefundId} of order {OrderId}, so it was not made",
                instruction.RefundId,
                recorded.OrderId);
            await _orders.ClearRefundAsync(orderNumber, recorded, ct);
            throw;
        }
    }

    /// <summary>Logs that a refund is taken as made because the order already shows it.</summary>
    /// <param name="orderId">The order id.</param>
    /// <param name="refunded">The total refunded on the order, in cents.</param>
    /// <param name="refundId">The host's refund id.</param>
    /// <param name="sentByThePlugin">Whether the journal shows this plugin sent the refund.</param>
    private void LogRepeat(string orderId, long refunded, string refundId, bool sentByThePlugin)
    {
        if (sentByThePlugin)
        {
            _logger.LogInformation(
                "Lemon Squeezy order {OrderId} has already refunded {Refunded}, so refund {RefundId} is a repeat and "
                + "nothing is sent",
                orderId,
                refunded,
                refundId);
            return;
        }

        // Nothing shows this plugin sent it: a refund made in the Lemon Squeezy dashboard raises the total too.
        _logger.LogWarning(
            "Lemon Squeezy order {OrderId} has already refunded {Refunded}, which covers refund {RefundId}, but this "
            + "plugin has no record of sending it; it may have been made in the Lemon Squeezy dashboard, so it is "
            + "taken as made and nothing is sent",
            orderId,
            refunded,
            refundId);
    }

    /// <summary>Checks that an order may be refunded, and reads its amounts.</summary>
    /// <param name="order">The order as Lemon Squeezy reports it.</param>
    /// <param name="orderId">The order id that was asked for.</param>
    /// <returns>The total of the order and the amount already refunded on it, in cents.</returns>
    /// <exception cref="LemonSqueezyRejectedException">The order may not be refunded.</exception>
    private (long Total, long Refunded) RequireRefundable(LemonSqueezyOrder order, string orderId)
    {
        if (!order.IsFor(orderId)
            || order.StoreId != _environment.StoreId
            || order.TestMode != LemonSqueezyModes.TestFlag(_environment.Mode))
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.AnswerForAnotherResource);
        }

        var status = LemonSqueezyStatusWords.Order(order.Status);
        if (status is not (LemonSqueezyOrderStatus.Paid
            or LemonSqueezyOrderStatus.PartialRefund
            or LemonSqueezyOrderStatus.Refunded))
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.OrderNotPaid);
        }

        if (!string.Equals(order.Currency, _environment.Currency.Alpha, StringComparison.Ordinal))
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.UnsupportedCurrency);
        }

        if (order.TotalMinor is not { } total
            || order.RefundedMinor is not { } refunded
            || !LemonSqueezyAmounts.IsPositive(total)
            || !LemonSqueezyAmounts.IsNotNegative(refunded))
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.AmountUnreadable);
        }

        return (total, refunded);
    }
}
