using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The attributes of a store as the API returns them; only the currency is read.</summary>
/// <param name="Currency">The currency code of the store, for example <c>USD</c>.</param>
internal sealed record LemonSqueezyStoreAttributesWire(
    [property: JsonPropertyName("currency")] string? Currency = null)
{
    /// <summary>Converts the wire attributes into the plugin store.</summary>
    /// <param name="id">The id of the resource that carried the attributes.</param>
    /// <returns>The store.</returns>
    public LemonSqueezyStore ToDomain(string? id)
    {
        return new LemonSqueezyStore(id, Currency);
    }
}
