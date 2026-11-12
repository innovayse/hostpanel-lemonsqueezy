using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The <c>product_options</c> of a create checkout request.</summary>
/// <param name="Name">The name the checkout shows for the product.</param>
/// <param name="RedirectUrl">The address the payer is sent to after a successful purchase.</param>
/// <param name="EnabledVariants">The ids of the only variants the checkout offers.</param>
internal sealed record LemonSqueezyProductOptionsWire(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("redirect_url")] string RedirectUrl,
    [property: JsonPropertyName("enabled_variants")] IReadOnlyList<long> EnabledVariants);
