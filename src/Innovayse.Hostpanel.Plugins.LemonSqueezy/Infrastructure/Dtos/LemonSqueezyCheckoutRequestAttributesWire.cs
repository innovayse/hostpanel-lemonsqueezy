using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The attributes of a create checkout request.</summary>
/// <param name="CustomPrice">The price of the checkout in cents.</param>
/// <param name="ProductOptions">The options that override the product.</param>
/// <param name="CheckoutOptions">The options of the checkout page.</param>
/// <param name="CheckoutData">The custom data.</param>
/// <param name="ExpiresAt">When the checkout expires, as an ISO 8601 UTC time.</param>
/// <param name="TestMode">Whether the checkout is created in test mode.</param>
internal sealed record LemonSqueezyCheckoutRequestAttributesWire(
    [property: JsonPropertyName("custom_price")] long CustomPrice,
    [property: JsonPropertyName("product_options")] LemonSqueezyProductOptionsWire ProductOptions,
    [property: JsonPropertyName("checkout_options")] LemonSqueezyCheckoutOptionsWire CheckoutOptions,
    [property: JsonPropertyName("checkout_data")] LemonSqueezyCustomDataWire CheckoutData,
    [property: JsonPropertyName("expires_at")] string ExpiresAt,
    [property: JsonPropertyName("test_mode")] bool TestMode);
