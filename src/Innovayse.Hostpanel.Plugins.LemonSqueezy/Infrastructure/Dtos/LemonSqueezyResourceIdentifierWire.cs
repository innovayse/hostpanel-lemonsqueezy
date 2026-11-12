using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>A JSON:API resource identifier: the type and the id of a resource a request points at.</summary>
/// <param name="Type">The resource type, for example <c>stores</c>.</param>
/// <param name="Id">The resource id, written as a string.</param>
internal sealed record LemonSqueezyResourceIdentifierWire(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("id")] string Id);
