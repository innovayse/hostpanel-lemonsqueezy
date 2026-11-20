namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>A Lemon Squeezy variant as the connection check needs to know it.</summary>
/// <param name="Id">The variant id; <see langword="null"/> when none was reported.</param>
internal sealed record LemonSqueezyVariant(string? Id)
{
    /// <summary>Tells whether this is the variant that was asked for.</summary>
    /// <param name="requestedId">The variant id that was asked for.</param>
    /// <returns><see langword="true"/> when the answer carries exactly that id.</returns>
    public bool IsFor(string requestedId)
    {
        return string.Equals(Id, requestedId, StringComparison.Ordinal);
    }
}
