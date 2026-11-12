using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The <c>checkout_data</c> of a create checkout request: the custom data the webhook returns.</summary>
/// <param name="Custom">The custom data, by name.</param>
internal sealed record LemonSqueezyCustomDataWire(
    [property: JsonPropertyName("custom")] IReadOnlyDictionary<string, string> Custom);
