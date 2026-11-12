using System.Text.Json;
using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The <c>meta</c> of a webhook; only the members the plugin uses.</summary>
/// <param name="EventName">The name of the event, for example <c>order_created</c>.</param>
/// <param name="TestMode">Whether the event happened in test mode.</param>
/// <param name="CustomData">The custom data of the checkout, read by <see cref="LemonSqueezyCustomData"/>.</param>
internal sealed record LemonSqueezyWebhookMetaWire(
    [property: JsonPropertyName("event_name")] string? EventName = null,
    [property: JsonPropertyName("test_mode")] bool? TestMode = null,
    [property: JsonPropertyName("custom_data")] JsonElement? CustomData = null);
