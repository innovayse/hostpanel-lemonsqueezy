namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// The plugin's own store failed: it refused a write because it is full, or it was unavailable. The host does not name
/// the exception type of such a failure, so every failure of a store call is wrapped in this one. The message carries
/// only the name of the original exception type, never its text, which could repeat what was written.
/// </summary>
internal sealed class LemonSqueezyStoreException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="causeType">The name of the type of the exception the store raised.</param>
    public LemonSqueezyStoreException(string causeType)
        : base($"The plugin store failed: {causeType}.")
    {
        CauseType = causeType;
    }

    /// <summary>Gets the name of the type of the exception the store raised.</summary>
    public string CauseType { get; }
}
