using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The body of a webhook delivery; only the members the plugin uses.</summary>
/// <param name="Meta">The event name, the mode and the custom data.</param>
/// <param name="Data">The order.</param>
internal sealed record LemonSqueezyWebhookWire(
    [property: JsonPropertyName("meta")] LemonSqueezyWebhookMetaWire? Meta = null,
    [property: JsonPropertyName("data")] LemonSqueezyWebhookDataWire? Data = null);
