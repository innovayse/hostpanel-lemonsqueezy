using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The body of a refund request.</summary>
/// <param name="Data">The refund.</param>
internal sealed record LemonSqueezyRefundRequestWire(
    [property: JsonPropertyName("data")] LemonSqueezyRefundRequestDataWire Data);
