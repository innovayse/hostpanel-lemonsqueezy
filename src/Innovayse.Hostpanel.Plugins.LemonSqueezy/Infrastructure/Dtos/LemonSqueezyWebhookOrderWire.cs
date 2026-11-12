using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The attributes of the order in a webhook; only the members the plugin uses.</summary>
/// <param name="StoreId">The id of the store, or <see langword="null"/> when absent or not a whole number.</param>
/// <param name="Status">The status word, for example <c>paid</c>.</param>
/// <param name="TestMode">Whether the order was made in test mode.</param>
/// <param name="FirstOrderItem">The first order item, which carries a test mode flag too.</param>
internal sealed record LemonSqueezyWebhookOrderWire(
    [property: JsonPropertyName("store_id")]
    [property: JsonConverter(typeof(LemonSqueezyExactIntegerConverter))]
    long? StoreId = null,
    [property: JsonPropertyName("status")] string? Status = null,
    [property: JsonPropertyName("test_mode")] bool? TestMode = null,
    [property: JsonPropertyName("first_order_item")] LemonSqueezyWebhookItemWire? FirstOrderItem = null);
