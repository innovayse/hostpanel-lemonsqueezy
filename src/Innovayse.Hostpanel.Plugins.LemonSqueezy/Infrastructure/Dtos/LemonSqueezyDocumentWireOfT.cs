using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>A JSON:API document that holds one resource, as the API answers a read or a create.</summary>
/// <typeparam name="TAttributes">The attributes of the resource.</typeparam>
/// <param name="Data">The resource.</param>
internal sealed record LemonSqueezyDocumentWire<TAttributes>(
    [property: JsonPropertyName("data")] LemonSqueezyResourceWire<TAttributes>? Data)
    where TAttributes : class;
