using System.Text.Json;
using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The <c>checkout_data</c> of a checkout as the API returns it.</summary>
/// <param name="Custom">
/// The custom data: an object when the checkout was created with some, and an empty array when it was not, which is
/// why it is kept as it came and read by <see cref="LemonSqueezyCustomData"/>.
/// </param>
internal sealed record LemonSqueezyCheckoutDataWire([property: JsonPropertyName("custom")] JsonElement? Custom);
