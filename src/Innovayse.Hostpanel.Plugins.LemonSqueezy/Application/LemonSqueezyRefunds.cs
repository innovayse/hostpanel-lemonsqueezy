using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;

/// <summary>
/// Refunds a paid order, once. Lemon Squeezy takes no idempotency key and answers a refund with the order, not with a
/// refund of its own, so a repeat is told from a new refund by the total refunded on the order: when it already reaches
/// what the host had refunded before plus this amount, the refund happened and nothing is sent. Money is moved only
/// after the order has been read from Lemon Squeezy and found to be a paid order of the configured store and mode.
/// </summary>
internal sealed class LemonSqueezyRefunds
{
    /// <summary>The calls to Lemon Squeezy.</summary>
    private readonly ILemonSqueezyApi _api;

    /// <summary>Finds the order of a checkout.</summary>
    private readonly LemonSqueezyOrderLocator _locator;

    /// <summary>The store, mode and currency every answer is checked against.</summary>
    private readonly LemonSqueezyEnvironment _environment;

    /// <summary>Structured logger; it never receives a key, a header or a body.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the refunds.</summary>
    /// <param name="api">The calls to Lemon Squeezy.</param>
    /// <param name="locator">Finds the order of a checkout.</param>
    /// <param name="environment">The store, mode and currency every answer is checked against.</param>
    /// <param name="logger">Structured logger.</param>
    public LemonSqueezyRefunds(
        ILemonSqueezyApi api,
        LemonSqueezyOrderLocator locator,
        LemonSqueezyEnvironment environment,
        ILogger logger)
    {
        _api = api;
        _locator = locator;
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
    /// paid, or Lemon Squeezy did not confirm the refund.
    /// </exception>
    /// <exception cref="Exception">
    /// A failure of a call to Lemon Squeezy. A refund request that timed out may still have been made, so it is raised,
    /// and the host's retry finds it through the refunded total.
    /// </exception>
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

        var orderId = location.OrderId
            ?? throw new LemonSqueezyRejectedException(LemonSqueezyRejection.OrderNotRecorded);
        var order = await _api.GetOrderAsync(orderId, ct)
            ?? throw new LemonSqueezyRejectedException(LemonSqueezyRejection.OrderUnknown);
        var (total, refunded) = RequireRefundable(order, orderId);

        // The host repeats AlreadyRefundedMinor on every retry, so the total after this refund is the same each time.
        var expected = instruction.AlreadyRefundedMinor + instruction.AmountMinor;
        var reference = LemonSqueezyRefundReferences.For(orderId, expected);
        if (refunded >= expected)
        {
            _logger.LogInformation(
                "Lemon Squeezy order {OrderId} has already refunded {Refunded}, so refund {RefundId} is a repeat and "
                + "nothing is sent",
                orderId,
                refunded,
                instruction.RefundId);
            return reference;
        }

        if (expected > total || instruction.AmountMinor > total - refunded)
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.RefundExceedsOrder);
        }

        var updated = await _api.RefundOrderAsync(orderId, instruction.AmountMinor, ct);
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
