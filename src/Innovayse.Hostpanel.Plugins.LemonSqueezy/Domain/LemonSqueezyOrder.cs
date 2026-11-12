namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>A Lemon Squeezy order as the plugin needs to know it. Every member is what the API reported.</summary>
/// <param name="Id">The order id; <see langword="null"/> when none was reported.</param>
/// <param name="StoreId">The id of the store the order belongs to, or <see langword="null"/>.</param>
/// <param name="Status">The status word exactly as reported, or <see langword="null"/>.</param>
/// <param name="Currency">The currency code exactly as reported, or <see langword="null"/>.</param>
/// <param name="TotalMinor">
/// The total of the order in cents, tax included, or <see langword="null"/> when none was reported or it is not a whole
/// number.
/// </param>
/// <param name="RefundedMinor">
/// The amount refunded on the order in cents, or <see langword="null"/> when none was reported or it is not a whole
/// number.
/// </param>
/// <param name="TestMode">Whether the order belongs to test mode, or <see langword="null"/> when not reported.</param>
internal sealed record LemonSqueezyOrder(
    string? Id,
    long? StoreId,
    string? Status,
    string? Currency,
    long? TotalMinor,
    long? RefundedMinor,
    bool? TestMode)
{
    /// <summary>Tells whether this is the order that was asked for.</summary>
    /// <param name="requestedId">The order id that was asked for.</param>
    /// <returns><see langword="true"/> when the answer carries exactly that id.</returns>
    public bool IsFor(string requestedId)
    {
        return string.Equals(Id, requestedId, StringComparison.Ordinal);
    }
}
