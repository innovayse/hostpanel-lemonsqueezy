using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The <c>source</c> of an error: where in the request the problem is.</summary>
/// <param name="Pointer">
/// A JSON pointer to the member of the request, for example <c>/data/attributes/custom_price</c>.
/// </param>
internal sealed record LemonSqueezyErrorSourceWire([property: JsonPropertyName("pointer")] string? Pointer);
