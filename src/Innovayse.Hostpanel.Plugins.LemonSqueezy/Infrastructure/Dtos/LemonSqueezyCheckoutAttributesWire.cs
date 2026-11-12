using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The attributes of a checkout as the API returns them.</summary>
/// <param name="StoreId">The id of the store, or <see langword="null"/> when absent or not a whole number.</param>
/// <param name="VariantId">The id of the variant, or <see langword="null"/> when absent or not a whole number.</param>
/// <param name="CustomPrice">
/// The custom price in cents, or <see langword="null"/> when absent or not a whole number.
/// </param>
/// <param name="CheckoutData">The prefill and custom data of the checkout.</param>
/// <param name="ExpiresAt">When the checkout expires, or <see langword="null"/> when it never does.</param>
/// <param name="TestMode">Whether the checkout belongs to test mode.</param>
/// <param name="Url">The address of the checkout page.</param>
internal sealed record LemonSqueezyCheckoutAttributesWire(
    [property: JsonPropertyName("store_id")]
    [property: JsonConverter(typeof(LemonSqueezyExactIntegerConverter))]
    long? StoreId = null,
    [property: JsonPropertyName("variant_id")]
    [property: JsonConverter(typeof(LemonSqueezyExactIntegerConverter))]
    long? VariantId = null,
    [property: JsonPropertyName("custom_price")]
    [property: JsonConverter(typeof(LemonSqueezyExactIntegerConverter))]
    long? CustomPrice = null,
    [property: JsonPropertyName("checkout_data")] LemonSqueezyCheckoutDataWire? CheckoutData = null,
    [property: JsonPropertyName("expires_at")] DateTimeOffset? ExpiresAt = null,
    [property: JsonPropertyName("test_mode")] bool? TestMode = null,
    [property: JsonPropertyName("url")] string? Url = null)
{
    /// <summary>Converts the wire attributes into the plugin checkout.</summary>
    /// <param name="id">The id of the resource that carried the attributes.</param>
    /// <returns>The checkout.</returns>
    public LemonSqueezyCheckout ToDomain(string? id)
    {
        return new LemonSqueezyCheckout(
            id,
            StoreId,
            VariantId,
            CustomPrice,
            TestMode,
            ExpiresAt,
            Url,
            LemonSqueezyCustomData.OrderNumber(CheckoutData?.Custom));
    }
}
