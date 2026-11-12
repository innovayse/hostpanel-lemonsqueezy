using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>A JSON:API resource object: its type, its id and its attributes.</summary>
/// <typeparam name="TAttributes">The attributes of the resource.</typeparam>
/// <param name="Type">The resource type, for example <c>checkouts</c>.</param>
/// <param name="Id">The resource id, which JSON:API writes as a string.</param>
/// <param name="Attributes">The attributes.</param>
internal sealed record LemonSqueezyResourceWire<TAttributes>(
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("attributes")] TAttributes? Attributes)
    where TAttributes : class;
