namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Exceptions;

/// <summary>
/// A call to Lemon Squeezy failed. It is the base of the typed failures of a call, so the application layer can tell,
/// without knowing the HTTP client, whether the failure proves the request had no effect on Lemon Squeezy's side.
/// </summary>
internal abstract class LemonSqueezyCallException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="message">The message, already free of anything that must not be shown.</param>
    /// <param name="provesNoEffect">Whether the failure proves the request changed nothing at Lemon Squeezy.</param>
    protected LemonSqueezyCallException(string message, bool provesNoEffect)
        : base(message)
    {
        ProvesNoEffect = provesNoEffect;
    }

    /// <summary>
    /// Gets a value indicating whether the failure proves the request changed nothing at Lemon Squeezy: it refused
    /// the request, so a repeat is safe. A timeout, a broken connection or a server fault proves nothing.
    /// </summary>
    public bool ProvesNoEffect { get; }
}
