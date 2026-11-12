namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>A Lemon Squeezy checkout as the plugin needs to know it. Every member is what the API reported.</summary>
/// <param name="Id">The checkout id, a UUID; <see langword="null"/> when none was reported.</param>
/// <param name="StoreId">The id of the store the checkout belongs to, or <see langword="null"/>.</param>
/// <param name="VariantId">The id of the variant the checkout is for, or <see langword="null"/>.</param>
/// <param name="CustomPriceMinor">
/// The custom price of the checkout in cents, or <see langword="null"/> when none was reported or it is not a whole
/// number.
/// </param>
/// <param name="TestMode">
/// Whether the checkout belongs to test mode, or <see langword="null"/> when not reported.
/// </param>
/// <param name="ExpiresAt">When the checkout expires, or <see langword="null"/> when it never does.</param>
/// <param name="Url">The address of the checkout page, or <see langword="null"/>.</param>
/// <param name="OrderNumber">
/// The host's order number from the custom data of the checkout, or <see langword="null"/> when there is none.
/// </param>
internal sealed record LemonSqueezyCheckout(
    string? Id,
    long? StoreId,
    long? VariantId,
    long? CustomPriceMinor,
    bool? TestMode,
    DateTimeOffset? ExpiresAt,
    string? Url,
    string? OrderNumber)
{
    /// <summary>Tells whether this is the checkout that was asked for.</summary>
    /// <param name="requestedId">The checkout id that was asked for.</param>
    /// <returns>
    /// <see langword="true"/> when the answer carries that id; a UUID is compared without regard to case.
    /// </returns>
    public bool IsFor(string requestedId)
    {
        return string.Equals(Id, requestedId, StringComparison.OrdinalIgnoreCase);
    }
}
