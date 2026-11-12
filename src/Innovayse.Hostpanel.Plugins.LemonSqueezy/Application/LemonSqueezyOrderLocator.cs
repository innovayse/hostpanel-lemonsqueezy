using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;

/// <summary>
/// Finds the order of a payment from its gateway order id, which is the id of the checkout. The API finds no order by
/// checkout, so the checkout is read for the host's order number it carries, and the number leads to the order id the
/// webhook recorded. A checkout that is not the one asked for, not of the configured store and mode, or without an
/// order number of this plugin is never followed.
/// </summary>
internal sealed class LemonSqueezyOrderLocator
{
    /// <summary>The calls to Lemon Squeezy.</summary>
    private readonly ILemonSqueezyApi _api;

    /// <summary>The orders the webhook recorded.</summary>
    private readonly LemonSqueezyOrderStore _orders;

    /// <summary>The store, mode and currency every answer is checked against.</summary>
    private readonly LemonSqueezyEnvironment _environment;

    /// <summary>Structured logger; it never receives a key, a header or a body.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the locator.</summary>
    /// <param name="api">The calls to Lemon Squeezy.</param>
    /// <param name="orders">The orders the webhook recorded.</param>
    /// <param name="environment">The store, mode and currency every answer is checked against.</param>
    /// <param name="logger">Structured logger.</param>
    public LemonSqueezyOrderLocator(
        ILemonSqueezyApi api, LemonSqueezyOrderStore orders, LemonSqueezyEnvironment environment, ILogger logger)
    {
        _api = api;
        _orders = orders;
        _environment = environment;
        _logger = logger;
    }

    /// <summary>Looks for the order of a checkout.</summary>
    /// <param name="checkoutId">The gateway order id, which is the checkout id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Unknown when Lemon Squeezy does not know the checkout, a mismatch when the answer cannot be trusted, otherwise
    /// the checkout with the record of its order when the webhook has recorded one.
    /// </returns>
    /// <exception cref="Exception">
    /// A failure of the call to Lemon Squeezy: it refused the call, or could not be reached in time. It is never read
    /// as a state.
    /// </exception>
    /// <exception cref="LemonSqueezyStoreException">The plugin store failed.</exception>
    public async Task<LemonSqueezyLocation> FindAsync(string checkoutId, CancellationToken ct)
    {
        var checkout = await _api.GetCheckoutAsync(checkoutId, ct);
        if (checkout is null)
        {
            return new LemonSqueezyLocation(LemonSqueezyLocationKind.Unknown, null, null, null);
        }

        if (!checkout.IsFor(checkoutId)
            || checkout.StoreId != _environment.StoreId
            || checkout.TestMode != LemonSqueezyModes.TestFlag(_environment.Mode)
            || checkout.OrderNumber is not { } orderNumber
            || !LemonSqueezyOrderLink.IsOrderNumber(orderNumber))
        {
            _logger.LogWarning(
                "Lemon Squeezy checkout {CheckoutId} was asked for but the answer is not that checkout, or is of "
                + "another store or mode, or carries no order number of this plugin, so it is not followed",
                checkoutId);
            return new LemonSqueezyLocation(LemonSqueezyLocationKind.Mismatch, null, null, null);
        }

        var recorded = await _orders.FindAsync(orderNumber, ct);
        return new LemonSqueezyLocation(LemonSqueezyLocationKind.Located, checkout, orderNumber, recorded);
    }
}
