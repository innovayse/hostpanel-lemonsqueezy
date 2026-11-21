using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;

/// <summary>
/// Refunds a paid order, once. Lemon Squeezy takes no idempotency key and answers a refund with the order, not with a
/// refund of its own, so a repeat is told from a new refund by the total refunded on the order: when it already reaches
/// what the host had refunded before plus this amount, the refund happened and nothing is sent. The host's refund id
/// and the amount are written to the order's journal before the request, so a retry that finds the order still showing
/// the old total never sends a second request: it is raised as unclear instead. The order is the one the host recorded
/// from this plugin's own paid status (<see cref="RefundInstruction.TransactionId"/>), or, for a payment the host holds
/// no order id for, the one found through the checkout and the webhook's record. Money is moved only after the order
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
    /// <exception cref="PluginStoreQuotaException">The journal could not be written.</exception>
    /// <exception cref="Exception">
    /// A failure of a call to Lemon Squeezy. A refund request that timed out may still have been made, so it is raised,
    /// and the host's retry finds it through the refunded total, or is refused as unclear while the order does not
    /// show it.
    /// </exception>
    /// <remarks>
    /// The store keeps at most one journal for an order, of the last refund started. While the order does not yet show
    /// that refund (its refunded total is below the total the journal expects), a new refund with another refund id is
    /// refused as unclear, because the first may have been made and not yet shown.
    /// </remarks>
    public async Task<string> RefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        var (orderId, knownNumber) = await OrderIdOfAsync(instruction, ct);
        var order = await _api.GetOrderAsync(orderId, ct)
            ?? throw new LemonSqueezyRejectedException(LemonSqueezyRejection.OrderUnknown);
        var (total, refunded) = RequireRefundable(order, orderId);

        // The host repeats AlreadyRefundedMinor on every retry, so the total after this refund is the same each time.
        var expected = instruction.AlreadyRefundedMinor + instruction.AmountMinor;
        var reference = LemonSqueezyRefundReferences.For(orderId, expected);
        var kept = await FindJournalAsync(instruction, orderId, knownNumber, ct);
        var journal = kept is not null && kept.RefundKey == LemonSqueezyRefundJournals.RefundKey(instruction.RefundId)
            ? kept
            : null;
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

        if (kept is not null && refunded < kept.ExpectedTotalMinor)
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
        await _orders.StartRefundAsync(orderId, instruction.RefundId, instruction.AmountMinor, expected, ct);
        var updated = await SendAsync(orderId, instruction, ct);
        if (!updated.IsFor(orderId)
            || updated.RefundedMinor is not { } after
            || after < refunded + instruction.AmountMinor)
        {
            _logger.LogWarning("Lemon Squeezy order {OrderId} did not confirm the refund", orderId);
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.RefundNotConfirmed);
        }

        _logger.LogInformation(
            "Lemon Squeezy order {OrderId} refunded {Amount} for refund {RefundId}",
            orderId,
            instruction.AmountMinor,
            instruction.RefundId);
        return reference;
    }

    /// <summary>
    /// Works out which order a refund is for. When the host holds the order id this plugin reported as the transaction
    /// id of the paid payment, that is the order: it needs no record, so a refund never depends on
    /// what the webhook wrote or on whether it has expired. Otherwise the order is the one the webhook recorded for the
    /// checkout.
    /// </summary>
    /// <param name="instruction">The refund.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The Lemon Squeezy order id and, when the checkout was read to find it, the host order number it carries.
    /// </returns>
    /// <exception cref="LemonSqueezyRejectedException">
    /// The checkout is unknown or cannot be trusted, or no order is recorded for it.
    /// </exception>
    /// <exception cref="Exception">A failure of the call that reads the checkout.</exception>
    private async Task<(string OrderId, string? OrderNumber)> OrderIdOfAsync(
        RefundInstruction instruction, CancellationToken ct)
    {
        if (instruction.TransactionId is { } transactionId
            && LemonSqueezyIdentifiers.ReadNumber(transactionId) is not null)
        {
            return (transactionId, null);
        }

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

        var orderId = location.Order?.OrderId
            ?? throw new LemonSqueezyRejectedException(LemonSqueezyRejection.OrderNotRecorded);
        return (orderId, location.OrderNumber);
    }

    /// <summary>
    /// Finds the journal of the refund started last on an order: the one under the order id, and, when there is none,
    /// the one earlier releases kept in the record of the payment attempt. The second read is a compatibility read for
    /// a refund that was in flight at the upgrade, which must not be sent again. It needs the order number the
    /// checkout carries, so a refund named by its order id reads the checkout for it. Only a confirmed absence lets
    /// the refund go: when the order number cannot be had, the journal cannot be ruled out.
    /// </summary>
    /// <param name="instruction">The refund.</param>
    /// <param name="orderId">The Lemon Squeezy order id.</param>
    /// <param name="knownOrderNumber">The order number, when the checkout has been read already.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The journal, or <see langword="null"/> when none is kept.</returns>
    /// <exception cref="LemonSqueezyRejectedException">
    /// The checkout is unknown or cannot be trusted, so an earlier journal cannot be ruled out and the outcome of the
    /// refund is unclear.
    /// </exception>
    /// <exception cref="Exception">A failure of the call that reads the checkout.</exception>
    private async Task<LemonSqueezyRefundStart?> FindJournalAsync(
        RefundInstruction instruction, string orderId, string? knownOrderNumber, CancellationToken ct)
    {
        if (await _orders.FindRefundAsync(orderId, ct) is { } current)
        {
            return current;
        }

        var orderNumber = knownOrderNumber
            ?? (await _locator.FindAsync(instruction.GatewayOrderId, ct)).OrderNumber;
        if (orderNumber is null)
        {
            // Unknown or untrusted checkout: an earlier journal cannot be read, so it cannot be ruled out, and
            // sending now could pay twice.
            _logger.LogWarning(
                "Lemon Squeezy order {OrderId} has no refund journal under its id and the checkout could not be read "
                + "for an earlier one, so refund {RefundId} is not sent",
                orderId,
                instruction.RefundId);
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.RefundOutcomeUnclear);
        }

        return await _orders.FindLegacyRefundAsync(orderId, orderNumber, ct);
    }

    /// <summary>
    /// Sends the refund. A refusal proves the refund was not made, so its journal is cleared and a retry may send it
    /// again; a timeout, a broken connection or a server fault proves nothing, so the journal stays.
    /// </summary>
    /// <param name="orderId">The Lemon Squeezy order id.</param>
    /// <param name="instruction">The refund.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order as Lemon Squeezy reports it after the refund.</returns>
    /// <exception cref="LemonSqueezyCallException">The call failed.</exception>
    private async Task<LemonSqueezyOrder> SendAsync(
        string orderId, RefundInstruction instruction, CancellationToken ct)
    {
        try
        {
            return await _api.RefundOrderAsync(orderId, instruction.AmountMinor, ct);
        }
        catch (LemonSqueezyCallException ex) when (ex.ProvesNoEffect)
        {
            // Logged first: if clearing the journal fails too, neither fact is lost.
            _logger.LogWarning(
                "Lemon Squeezy refused refund {RefundId} of order {OrderId}, so it was not made",
                instruction.RefundId,
                orderId);
            await _orders.ClearRefundAsync(orderId, ct);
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
