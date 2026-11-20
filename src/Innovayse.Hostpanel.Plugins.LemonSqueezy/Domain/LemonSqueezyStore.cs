namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>A Lemon Squeezy store as the connection check needs to know it. Every member is what the API reported.</summary>
/// <param name="Id">The store id; <see langword="null"/> when none was reported.</param>
/// <param name="Currency">The currency code of the store exactly as reported, or <see langword="null"/>.</param>
internal sealed record LemonSqueezyStore(string? Id, string? Currency)
{
    /// <summary>Tells whether this is the store that was asked for.</summary>
    /// <param name="requestedId">The store id that was asked for.</param>
    /// <returns><see langword="true"/> when the answer carries exactly that id.</returns>
    public bool IsFor(string requestedId)
    {
        return string.Equals(Id, requestedId, StringComparison.Ordinal);
    }
}
