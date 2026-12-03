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
/// <param name="PayerEmail">
/// The payer's e-mail address that prefills the checkout, already checked by <see cref="LemonSqueezyPayerEmails"/>, or
/// <see langword="null"/> to leave it for the payer to type. Personal data: never logged.
/// </param>
/// <param name="Locale">
/// The language of the checkout page, a code Lemon Squeezy documents (<see cref="LemonSqueezyLocales"/>), or
/// <see langword="null"/> for the store's own language.
/// </param>
/// <param name="PayerName">
/// The payer's name that prefills the checkout, already checked by <see cref="LemonSqueezyPayerNames"/>, or
/// <see langword="null"/> to leave it for the payer to type. Personal data: never logged.
/// </param>
/// <param name="BillingCountry">
/// The payer's billing country that prefills the checkout, already checked by <see cref="LemonSqueezyBillingCountries"/>
/// (an upper case ISO 3166-1 alpha-2 code), or <see langword="null"/> to leave it for the payer to pick.
/// </param>
internal sealed record LemonSqueezyCheckoutOrder(
    string OrderNumber,
    long AmountMinor,
    string ReturnUrl,
    string ProductName,
    long StoreId,
    long VariantId,
    bool TestMode,
    DateTimeOffset ExpiresAt,
    string? PayerEmail,
    string? Locale,
    string? PayerName,
    string? BillingCountry = null);
