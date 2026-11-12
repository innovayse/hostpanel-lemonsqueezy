namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// The currencies the plugin charges in. Lemon Squeezy takes and reports amounts as whole numbers of cents of the store
/// currency, which is the host's own minor unit for these currencies, so there is no conversion to get wrong. Only
/// currencies with two decimals are listed, because the documentation says cents and nothing about other exponents.
/// </summary>
internal static class LemonSqueezyCurrencies
{
    /// <summary>The currencies the plugin charges in.</summary>
    private static readonly LemonSqueezyCurrency[] Supported =
    [
        new("AUD", "036"),
        new("CAD", "124"),
        new("CHF", "756"),
        new("DKK", "208"),
        new("EUR", "978"),
        new("GBP", "826"),
        new("NOK", "578"),
        new("NZD", "554"),
        new("PLN", "985"),
        new("SEK", "752"),
        new("SGD", "702"),
        new("USD", "840"),
    ];

    /// <summary>
    /// Finds a currency by its alphabetic code. The match is exact: the codes are upper case, and a code in another
    /// case, with spaces around it or with a suffix is not a currency.
    /// </summary>
    /// <param name="alpha">The code; may be <see langword="null"/>.</param>
    /// <returns>The currency, or <see langword="null"/> when the plugin does not charge in it.</returns>
    public static LemonSqueezyCurrency? FromAlpha(string? alpha)
    {
        return Supported.FirstOrDefault(c => string.Equals(c.Alpha, alpha, StringComparison.Ordinal));
    }
}
