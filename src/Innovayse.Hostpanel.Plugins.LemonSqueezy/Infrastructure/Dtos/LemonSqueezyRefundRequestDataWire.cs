using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The <c>data</c> resource of a refund request: the order and the amount.</summary>
/// <param name="Type">The resource type, <c>orders</c>.</param>
/// <param name="Id">The order id.</param>
/// <param name="Attributes">The attributes.</param>
internal sealed record LemonSqueezyRefundRequestDataWire(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("attributes")] LemonSqueezyRefundRequestAttributesWire Attributes);
