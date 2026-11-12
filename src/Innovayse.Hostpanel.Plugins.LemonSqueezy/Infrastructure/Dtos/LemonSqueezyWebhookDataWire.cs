using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The <c>data</c> resource of a webhook: the order.</summary>
/// <param name="Type">The resource type, <c>orders</c> for the events the plugin acts on.</param>
/// <param name="Id">The resource id, written as a string.</param>
/// <param name="Attributes">The attributes of the order.</param>
internal sealed record LemonSqueezyWebhookDataWire(
    [property: JsonPropertyName("type")] string? Type = null,
    [property: JsonPropertyName("id")] string? Id = null,
    [property: JsonPropertyName("attributes")] LemonSqueezyWebhookOrderWire? Attributes = null);
