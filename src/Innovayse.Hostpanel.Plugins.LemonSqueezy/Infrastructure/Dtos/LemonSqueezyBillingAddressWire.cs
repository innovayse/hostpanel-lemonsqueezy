using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The <c>checkout_data.billing_address</c> of a create checkout request: what prefills the address form.</summary>
/// <param name="Country">The ISO 3166-1 alpha-2 country code, in upper case.</param>
internal sealed record LemonSqueezyBillingAddressWire([property: JsonPropertyName("country")] string Country);
