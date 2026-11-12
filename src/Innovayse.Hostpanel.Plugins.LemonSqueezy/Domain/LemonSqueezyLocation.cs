using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>Where the search for the order of a checkout ended.</summary>
/// <param name="Kind">How far the search got.</param>
/// <param name="Checkout">
/// The checkout, set when <paramref name="Kind"/> is <see cref="LemonSqueezyLocationKind.Located"/> and
/// <see langword="null"/> otherwise.
/// </param>
/// <param name="OrderNumber">
/// The host's order number the checkout carries, set exactly when <paramref name="Checkout"/> is.
/// </param>
/// <param name="OrderId">
/// The id of the order the webhook recorded for the checkout, or <see langword="null"/> when none is recorded yet.
/// </param>
internal sealed record LemonSqueezyLocation(
    LemonSqueezyLocationKind Kind,
    LemonSqueezyCheckout? Checkout,
    string? OrderNumber,
    string? OrderId);
