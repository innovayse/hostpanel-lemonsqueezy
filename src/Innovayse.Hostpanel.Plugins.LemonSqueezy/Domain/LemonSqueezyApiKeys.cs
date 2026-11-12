namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// The shape of a Lemon Squeezy API key. The documentation says nothing about its characters, so the plugin only
/// checks what must hold for the key to travel in an <c>Authorization</c> header at all: visible ASCII characters and
/// no space, in a plausible length.
/// </summary>
internal static class LemonSqueezyApiKeys
{
    /// <summary>The fewest characters a key may have; anything shorter is a typo, not a key.</summary>
    private const int MinLength = 16;

    /// <summary>The most characters a key may have; the keys are long signed tokens, but not unbounded.</summary>
    private const int MaxLength = 8192;

    /// <summary>Tells whether a text can be sent as an API key.</summary>
    /// <param name="key">The key; never written to a log or a message.</param>
    /// <returns><see langword="true"/> when it is made of visible ASCII characters in a plausible length.</returns>
    public static bool IsWellFormed(string key)
    {
        return key.Length is >= MinLength and <= MaxLength && key.All(c => c is > ' ' and < '\u007f');
    }
}
