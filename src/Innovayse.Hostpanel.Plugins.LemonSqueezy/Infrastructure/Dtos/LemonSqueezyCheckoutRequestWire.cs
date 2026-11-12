using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The body of a create checkout request.</summary>
/// <param name="Data">The checkout to create.</param>
internal sealed record LemonSqueezyCheckoutRequestWire(
    [property: JsonPropertyName("data")] LemonSqueezyCheckoutRequestDataWire Data);
