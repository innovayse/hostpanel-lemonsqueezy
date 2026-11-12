using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The attributes of a refund request.</summary>
/// <param name="Amount">The amount to refund in cents.</param>
internal sealed record LemonSqueezyRefundRequestAttributesWire([property: JsonPropertyName("amount")] long Amount);
