using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The <c>data</c> resource of a create checkout request.</summary>
/// <param name="Type">The resource type, <c>checkouts</c>.</param>
/// <param name="Attributes">The attributes.</param>
/// <param name="Relationships">The store and the variant.</param>
internal sealed record LemonSqueezyCheckoutRequestDataWire(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("attributes")] LemonSqueezyCheckoutRequestAttributesWire Attributes,
    [property: JsonPropertyName("relationships")] LemonSqueezyCheckoutRelationshipsWire Relationships);
