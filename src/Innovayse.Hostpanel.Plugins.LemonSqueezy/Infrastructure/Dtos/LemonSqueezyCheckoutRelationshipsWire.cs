using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The relationships of a create checkout request.</summary>
/// <param name="Store">The store the checkout belongs to.</param>
/// <param name="Variant">The variant the checkout is for.</param>
internal sealed record LemonSqueezyCheckoutRelationshipsWire(
    [property: JsonPropertyName("store")] LemonSqueezyRelationshipWire Store,
    [property: JsonPropertyName("variant")] LemonSqueezyRelationshipWire Variant);
