using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;

/// <summary>
/// Works out the state of a payment from what Lemon Squeezy reports. The money is read from the API and never from the
/// webhook: the webhook only says which order belongs to the checkout, and the order itself is fetched and checked. An
/// answer that does not check out is pending and logged, so it credits nothing.
/// </summary>
internal sealed class LemonSqueezyStatusReader
{
    /// <summary>
    /// How long after a checkout expired a payment without an order is still awaited. A payer can pay in the last
    /// seconds of the checkout, and the webhook is retried for a few minutes after a failure, so declining at the very
    /// instant of expiry could decline a payment that is on its way. The grace is the plugin's own choice.
    /// </summary>
    public static readonly TimeSpan ExpiryGrace = TimeSpan.FromHours(1);

    /// <summary>The calls to Lemon Squeezy.</summary>
    private readonly ILemonSqueezyApi _api;

    /// <summary>Finds the order of a checkout.</summary>
    private readonly LemonSqueezyOrderLocator _locator;

    /// <summary>The orders the webhook recorded, from which an order that failed is removed.</summary>
    private readonly LemonSqueezyOrderStore _orders;

    /// <summary>The store, mode and currency every answer is checked against.</summary>
    private readonly LemonSqueezyEnvironment _environment;

    /// <summary>Structured logger; it never receives a key, a header or a body.</summary>
    private readonly ILogger _logger;

    /// <summary>The clock the expiry of a checkout is measured with.</summary>
    private readonly TimeProvider _clock;

    /// <summary>Initializes the reader.</summary>
    /// <param name="api">The calls to Lemon Squeezy.</param>
    /// <param name="locator">Finds the order of a checkout.</param>
    /// <param name="orders">The orders the webhook recorded.</param>
    /// <param name="environment">The store, mode and currency every answer is checked against.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="clock">The clock the expiry of a checkout is measured with.</param>
    public LemonSqueezyStatusReader(
        ILemonSqueezyApi api,
        LemonSqueezyOrderLocator locator,
        LemonSqueezyOrderStore orders,
        LemonSqueezyEnvironment environment,
        ILogger logger,
        TimeProvider clock)
    {
        _api = api;
        _locator = locator;
        _orders = orders;
        _environment = environment;
        _logger = logger;
        _clock = clock;
    }

    /// <summary>Reads the state of the payment of a checkout.</summary>
    /// <param name="checkoutId">The gateway order id, which is the checkout id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The state, or <see langword="null"/> when Lemon Squeezy says it does not know the checkout.</returns>
    /// <exception cref="Exception">
    /// A failure of a call to Lemon Squeezy: it refused the call, or could not be reached
    /// in time. It is never read as a state, so the host asks again.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The order status read is not a defined status.</exception>
    public async Task<GatewayPaymentStatus?> ReadAsync(string checkoutId, CancellationToken ct)
    {
        var location = await _locator.FindAsync(checkoutId, ct);
        if (location.Kind == LemonSqueezyLocationKind.Unknown)
        {
            return null;
        }

        if (location is not { Checkout: { } checkout, OrderNumber: { } orderNumber })
        {
            return Pending(LemonSqueezyCheckoutState.Unknown);
        }

        if (location.Order is not { OrderId: var orderId })
        {
            return WithoutOrder(checkout);
        }

        var order = await _api.GetOrderAsync(orderId, ct);
        if (order is null || !order.IsFor(orderId) || order.StoreId != _environment.StoreId)
        {
            _logger.LogWarning(
                "Lemon Squeezy order {OrderId} was asked for but is unknown, or the answer is not that order or is of "
                + "another store, so it is reported as pending",
                orderId);
            return Pending(LemonSqueezyCheckoutState.Unknown);
        }

        var status = LemonSqueezyStatusWords.Order(order.Status);
        switch (status)
        {
            case LemonSqueezyOrderStatus.Paid:
                return ReadPaid(order, orderId, checkout);
            case LemonSqueezyOrderStatus.Pending:
            case LemonSqueezyOrderStatus.Unknown:
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, status.ToString());
            case LemonSqueezyOrderStatus.PartialRefund:
                _logger.LogWarning(
                    "Lemon Squeezy order {OrderId} is partly refunded, so it is reported as pending: only an order "
                    + "that is paid counts as paid",
                    orderId);
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, status.ToString());
            case LemonSqueezyOrderStatus.Fraudulent:
                _logger.LogWarning(
                    "Lemon Squeezy judged order {OrderId} fraudulent, so it is reported as reversed: the payment is "
                    + "taken back without a refund from the host",
                    orderId);
                // No refund can follow a fraudulent order, so its record is worth no key.
                await _orders.RemoveAsync(orderNumber, orderId, ct);
                return new GatewayPaymentStatus(GatewayPaymentState.Reversed, null, status.ToString());
            case LemonSqueezyOrderStatus.Failed:
                LogDeclined(orderId, status);
                // No refund can follow an order that failed, so its record is worth no key.
                await _orders.RemoveAsync(orderNumber, orderId, ct);
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, status.ToString());
            case LemonSqueezyOrderStatus.Refunded:
                LogDeclined(orderId, status);
                // The record stays: the host may retry the last refund after its answer was lost, and the retry
                // needs the order to answer the same reference.
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, status.ToString());
            default:
                throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown order status.");
        }
    }

    /// <summary>Logs that an order ended without being paid.</summary>
    /// <param name="orderId">The order id.</param>
    /// <param name="status">The final status of the order.</param>
    private void LogDeclined(string orderId, LemonSqueezyOrderStatus status)
    {
        _logger.LogWarning(
            "Lemon Squeezy order {OrderId} ended with status {Status}, so it is reported as declined; the host may "
            + "have credited it earlier",
            orderId,
            status);
    }

    /// <summary>Builds a pending state for an answer that cannot be trusted.</summary>
    /// <param name="state">What is known about the checkout.</param>
    /// <returns>A pending state with the name of <paramref name="state"/> as its raw status.</returns>
    private static GatewayPaymentStatus Pending(LemonSqueezyCheckoutState state)
    {
        return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, state.ToString());
    }

    /// <summary>
    /// Works out the state of a checkout no order was recorded for: pending while the checkout is open and for a while
    /// after it expired, declined after that.
    /// </summary>
    /// <param name="checkout">The checkout.</param>
    /// <returns>The state.</returns>
    private GatewayPaymentStatus WithoutOrder(LemonSqueezyCheckout checkout)
    {
        if (checkout.ExpiresAt is { } expiresAt && _clock.GetUtcNow() >= expiresAt + ExpiryGrace)
        {
            return new GatewayPaymentStatus(
                GatewayPaymentState.Declined, null, LemonSqueezyCheckoutState.Expired.ToString());
        }

        return Pending(LemonSqueezyCheckoutState.AwaitingOrder);
    }

    /// <summary>
    /// Checks an order that says it is paid. It counts as paid only when it is of the configured mode, in the
    /// configured currency, and the amount of the invoice it holds (its total when the tax is inside the price, its
    /// subtotal when the store adds tax on top, so a tax added on top is not counted) is a positive whole number equal
    /// to the custom price of the checkout.
    /// </summary>
    /// <param name="order">The order as Lemon Squeezy reports it.</param>
    /// <param name="orderId">The order id, which is the transaction id.</param>
    /// <param name="checkout">The checkout, whose custom price is what the payer was asked to pay.</param>
    /// <returns>Paid when everything checks out, otherwise pending with a warning.</returns>
    private GatewayPaymentStatus ReadPaid(LemonSqueezyOrder order, string orderId, LemonSqueezyCheckout checkout)
    {
        if (order.TestMode != LemonSqueezyModes.TestFlag(_environment.Mode))
        {
            return Doubt(orderId, "is of the other mode");
        }

        if (!string.Equals(order.Currency, _environment.Currency.Alpha, StringComparison.Ordinal))
        {
            return Doubt(orderId, "is in another currency than the one this plugin charges in");
        }

        if (!LemonSqueezyAmounts.IsPositive(order.InvoiceAmountMinor)
            || order.InvoiceAmountMinor != checkout.CustomPriceMinor)
        {
            return Doubt(orderId, "has an amount, tax left out, that is not what the checkout asked for");
        }

        return new GatewayPaymentStatus(
            GatewayPaymentState.Paid,
            orderId,
            LemonSqueezyOrderStatus.Paid.ToString(),
            order.InvoiceAmountMinor,
            _environment.Currency.Numeric);
    }

    /// <summary>Builds the pending state of a paid order that does not check out, and logs why.</summary>
    /// <param name="orderId">The order id.</param>
    /// <param name="reason">What is wrong with the order, as a phrase that follows its id.</param>
    /// <returns>A pending state.</returns>
    private GatewayPaymentStatus Doubt(string orderId, string reason)
    {
        _logger.LogWarning(
            "Lemon Squeezy order {OrderId} says it is paid but {Reason}, so it is reported as pending",
            orderId,
            reason);
        return Pending(LemonSqueezyCheckoutState.Unknown);
    }
}
