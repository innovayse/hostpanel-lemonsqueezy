using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The <c>checkout_options</c> of a create checkout request.</summary>
/// <param name="Discount">Whether the checkout shows the discount code field; <see langword="false"/> hides it.</param>
internal sealed record LemonSqueezyCheckoutOptionsWire(
    [property: JsonPropertyName("discount")] bool Discount);
