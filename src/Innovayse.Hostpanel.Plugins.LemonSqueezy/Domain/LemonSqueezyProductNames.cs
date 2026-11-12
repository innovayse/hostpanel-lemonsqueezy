namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// The product name a checkout shows to the payer. The variant behind a checkout has its own name, which says nothing
/// about the invoice, so each checkout carries a name of its own: the invoice text, or else the order number.
/// </summary>
internal static class LemonSqueezyProductNames
{
    /// <summary>
    /// The longest name in characters the plugin sends. It is a conservative limit chosen by the plugin, because the
    /// API reference states no length for this field: a longer invoice text is cut instead of risking a refused
    /// checkout.
    /// </summary>
    public const int MaxLength = 100;

    /// <summary>Builds the product name of a checkout.</summary>
    /// <param name="description">The invoice text; may be <see langword="null"/> or blank.</param>
    /// <param name="orderNumber">The host's order number, used when there is no usable invoice text.</param>
    /// <returns>The name, at most <see cref="MaxLength"/> characters, never cut inside a surrogate pair.</returns>
    public static string For(string? description, string orderNumber)
    {
        var name = string.IsNullOrWhiteSpace(description) ? orderNumber : description.Trim();
        if (name.Length <= MaxLength)
        {
            return name;
        }

        var length = char.IsHighSurrogate(name[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
        return name[..length];
    }
}
