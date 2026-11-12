using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// Reads the identifiers of Lemon Squeezy exactly. A checkout id is a UUID; the id of an order, a store or a variant is
/// a positive whole number. Anything else is not an identifier, whatever it looks like.
/// </summary>
internal static class LemonSqueezyIdentifiers
{
    /// <summary>The length of a UUID in its hyphenated form.</summary>
    private const int UuidLength = 36;

    /// <summary>The most digits a number is read from, so the value always fits a 64-bit integer.</summary>
    private const int MaxDigits = 18;

    /// <summary>The format specifier of a hyphenated UUID.</summary>
    private const string UuidFormat = "D";

    /// <summary>Tells whether a text is a checkout id: a hyphenated UUID and nothing else.</summary>
    /// <param name="value">The text; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for a hyphenated UUID.</returns>
    public static bool IsCheckoutId(string? value)
    {
        return value is { Length: UuidLength } && Guid.TryParseExact(value, UuidFormat, out _);
    }

    /// <summary>
    /// Reads a positive whole number written as plain digits: no sign, no space, no leading zero, no more than 18
    /// digits.
    /// </summary>
    /// <param name="value">The text; may be <see langword="null"/>.</param>
    /// <returns>The number, or <see langword="null"/> when the text is not one.</returns>
    public static long? ReadNumber(string? value)
    {
        if (string.IsNullOrEmpty(value)
            || value.Length > MaxDigits
            || value[0] == '0'
            || !value.All(char.IsAsciiDigit))
        {
            return null;
        }

        return long.Parse(value, CultureInfo.InvariantCulture);
    }
}
