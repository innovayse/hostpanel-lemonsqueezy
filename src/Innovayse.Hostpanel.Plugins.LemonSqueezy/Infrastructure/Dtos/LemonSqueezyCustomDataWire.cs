using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>
/// The <c>checkout_data</c> of a create checkout request: the e-mail address and the name that prefill the page and
/// the custom data the webhook returns.
/// </summary>
/// <param name="Custom">The custom data, by name.</param>
/// <param name="Email">
/// The payer's address that prefills the checkout; left out of the request when <see langword="null"/>. Personal data.
/// </param>
/// <param name="Name">
/// The payer's name that prefills the checkout; left out of the request when <see langword="null"/>. Personal data.
/// </param>
/// <param name="BillingAddress">
/// The billing address that prefills the checkout (the country only); left out of the request when
/// <see langword="null"/>.
/// </param>
internal sealed record LemonSqueezyCustomDataWire(
    [property: JsonPropertyName("custom")] IReadOnlyDictionary<string, string> Custom,
    [property: JsonPropertyName("email")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Email = null,
    [property: JsonPropertyName("name")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Name = null,
    [property: JsonPropertyName("billing_address")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    LemonSqueezyBillingAddressWire? BillingAddress = null);
