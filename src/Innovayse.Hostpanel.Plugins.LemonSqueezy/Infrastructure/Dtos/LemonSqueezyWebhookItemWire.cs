using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The first order item of an order in a webhook, which carries a test mode flag.</summary>
/// <param name="TestMode">Whether the order was made in test mode.</param>
internal sealed record LemonSqueezyWebhookItemWire([property: JsonPropertyName("test_mode")] bool? TestMode);
