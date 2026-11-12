namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>Everything a checkout is created from.</summary>
/// <param name="OrderNumber">The host's order number, carried in the custom data of the checkout.</param>
/// <param name="AmountMinor">The invoice amount in cents, the custom price of the checkout.</param>
/// <param name="ReturnUrl">The https address the payer is sent to after a successful purchase.</param>
/// <param name="ProductName">The name the checkout shows to the payer.</param>
/// <param name="StoreId">The id of the store of the mode.</param>
/// <param name="VariantId">The id of the variant the checkout is created on.</param>
/// <param name="TestMode">Whether the checkout is created in test mode.</param>
/// <param name="ExpiresAt">When the checkout expires.</param>
internal sealed record LemonSqueezyCheckoutOrder(
    string OrderNumber,
    long AmountMinor,
    string ReturnUrl,
    string ProductName,
    long StoreId,
    long VariantId,
    bool TestMode,
    DateTimeOffset ExpiresAt);
