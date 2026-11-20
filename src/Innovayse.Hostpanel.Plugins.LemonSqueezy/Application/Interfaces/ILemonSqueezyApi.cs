using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;

/// <summary>
/// The calls this plugin makes to Lemon Squeezy. The application layer depends on this port, never on the HTTP client.
/// </summary>
internal interface ILemonSqueezyApi
{
    /// <summary>Creates a checkout for one payment.</summary>
    /// <param name="order">What the checkout is created from.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The checkout as Lemon Squeezy reports it.</returns>
    Task<LemonSqueezyCheckout> CreateCheckoutAsync(LemonSqueezyCheckoutOrder order, CancellationToken ct);

    /// <summary>Reads a checkout.</summary>
    /// <param name="checkoutId">The checkout id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The checkout, or <see langword="null"/> when Lemon Squeezy says it does not know it.</returns>
    Task<LemonSqueezyCheckout?> GetCheckoutAsync(string checkoutId, CancellationToken ct);

    /// <summary>Reads an order.</summary>
    /// <param name="orderId">The order id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order, or <see langword="null"/> when Lemon Squeezy says it does not know it.</returns>
    Task<LemonSqueezyOrder?> GetOrderAsync(string orderId, CancellationToken ct);

    /// <summary>
    /// Refunds an order, fully or in part. Lemon Squeezy takes no idempotency key, so a repeat refunds again.
    /// </summary>
    /// <param name="orderId">The order id.</param>
    /// <param name="amountMinor">The amount to refund, in cents.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order with its refunded amount updated.</returns>
    Task<LemonSqueezyOrder> RefundOrderAsync(string orderId, long amountMinor, CancellationToken ct);

    /// <summary>Reads a store. It is the cheap authenticated read the connection check makes.</summary>
    /// <param name="storeId">The store id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The store, or <see langword="null"/> when Lemon Squeezy says it does not know it.</returns>
    Task<LemonSqueezyStore?> GetStoreAsync(string storeId, CancellationToken ct);

    /// <summary>Reads a variant.</summary>
    /// <param name="variantId">The variant id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The variant, or <see langword="null"/> when Lemon Squeezy says it does not know it.</returns>
    Task<LemonSqueezyVariant?> GetVariantAsync(string variantId, CancellationToken ct);
}
