using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The <c>checkout_options</c> of a create checkout request.</summary>
/// <param name="Discount">Whether the checkout shows the discount code field; <see langword="false"/> hides it.</param>
/// <param name="Locale">
/// The language of the checkout page; left out of the request when <see langword="null"/>, so the store's own language
/// applies.
/// </param>
internal sealed record LemonSqueezyCheckoutOptionsWire(
    [property: JsonPropertyName("discount")] bool Discount,
    [property: JsonPropertyName("locale")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Locale = null);
