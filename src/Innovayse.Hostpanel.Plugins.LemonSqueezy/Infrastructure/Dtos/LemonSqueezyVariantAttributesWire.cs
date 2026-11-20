using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The attributes of a variant as the API returns them; none is read, only that the variant exists.</summary>
internal sealed record LemonSqueezyVariantAttributesWire
{
    /// <summary>Converts the wire attributes into the plugin variant.</summary>
    /// <param name="id">The id of the resource that carried the attributes.</param>
    /// <returns>The variant.</returns>
    public LemonSqueezyVariant ToDomain(string? id)
    {
        return new LemonSqueezyVariant(id);
    }
}
