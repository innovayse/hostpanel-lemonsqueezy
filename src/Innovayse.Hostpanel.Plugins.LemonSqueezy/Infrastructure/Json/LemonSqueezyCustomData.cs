using System.Text.Json;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Json;

/// <summary>
/// Reads the custom data Lemon Squeezy returns, in a checkout and in a webhook alike. It is the one place that knows
/// the shape of the data: an object when the checkout was created with custom data, an empty array when it was not.
/// </summary>
internal static class LemonSqueezyCustomData
{
    /// <summary>Reads the host's order number out of the custom data.</summary>
    /// <param name="custom">The custom data as it came; may be <see langword="null"/>.</param>
    /// <returns>
    /// The order number when the custom data is an object whose order member is a string, otherwise
    /// <see langword="null"/>. A number or any other kind of value is not an order number, so it is not read as one.
    /// </returns>
    public static string? OrderNumber(JsonElement? custom)
    {
        if (custom is not { ValueKind: JsonValueKind.Object } data
            || !data.TryGetProperty(LemonSqueezyOrderLink.CustomDataKey, out var member)
            || member.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return member.GetString();
    }
}
