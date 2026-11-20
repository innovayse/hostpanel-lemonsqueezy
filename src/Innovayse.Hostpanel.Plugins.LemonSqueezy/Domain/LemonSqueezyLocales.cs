namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// The languages Lemon Squeezy documents for the checkout page (<c>checkout_options.locale</c>). A language outside the
/// list is not sent, so the page opens in the store's own language instead of the request being refused.
/// </summary>
internal static class LemonSqueezyLocales
{
    /// <summary>The documented locale codes, by the lower case form of the code.</summary>
    private static readonly Dictionary<string, string> Supported = new[]
    {
        "bg", "hr", "cs", "da", "nl", "en", "et", "fil", "fi", "fr", "de", "el", "hu", "id", "it", "ja", "ko", "lv",
        "lt", "ms", "mt", "pl", "pt", "ro", "ru", "zh-CN", "sk", "sl", "es", "sv", "th", "tr", "vi",
    }.ToDictionary(code => code.ToLowerInvariant(), code => code, StringComparer.Ordinal);

    /// <summary>Finds the locale of the page for the language the host asked for.</summary>
    /// <param name="language">
    /// The language of the payment page the host asked for, an ISO 639-1 code, optionally with a region
    /// (<c>en-US</c>); may be <see langword="null"/>.
    /// </param>
    /// <returns>
    /// The documented locale code, or <see langword="null"/> when there is no language or Lemon Squeezy documents none
    /// for it.
    /// </returns>
    public static string? For(string? language)
    {
        var code = language?.Trim().Replace('_', '-').ToLowerInvariant();
        if (string.IsNullOrEmpty(code))
        {
            return null;
        }

        if (Supported.TryGetValue(code, out var exact))
        {
            return exact;
        }

        var dash = code.IndexOf('-');
        return dash > 0 && Supported.TryGetValue(code[..dash], out var general) ? general : null;
    }
}
