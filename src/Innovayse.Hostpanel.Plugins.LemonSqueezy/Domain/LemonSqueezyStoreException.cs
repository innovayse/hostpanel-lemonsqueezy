namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// The plugin's own store refused a write because it already holds the most keys the host allows. No other failure of
/// a store call is wrapped: it is the host's own.
/// </summary>
internal sealed class LemonSqueezyStoreException : Exception
{
    /// <summary>Initializes the exception.</summary>
    public LemonSqueezyStoreException()
        : base("The plugin store is full: it holds the most keys it may.")
    {
    }
}
