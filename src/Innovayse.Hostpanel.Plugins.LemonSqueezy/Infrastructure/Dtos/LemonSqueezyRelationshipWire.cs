using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>A relationship of a request: the resource it points at.</summary>
/// <param name="Data">The identifier of the related resource.</param>
internal sealed record LemonSqueezyRelationshipWire(
    [property: JsonPropertyName("data")] LemonSqueezyResourceIdentifierWire Data);
