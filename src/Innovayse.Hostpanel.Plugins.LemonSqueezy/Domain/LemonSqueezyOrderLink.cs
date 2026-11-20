using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// The link between a checkout and its order. Lemon Squeezy returns the custom data of a checkout in the webhook of the
/// order, so the host's order number travels in the custom data and the plugin's store is keyed from it: one key per
/// payment attempt, found again from the checkout, which carries the same custom data.
/// </summary>
internal static class LemonSqueezyOrderLink
{
    /// <summary>The name of the custom data member that holds the host's order number.</summary>
    public const string CustomDataKey = "hostpanel_order";

    /// <summary>
    /// The most characters an order number may have. The host's order numbers are short; the bound only keeps a
    /// hostile value out of the custom data and the store.
    /// </summary>
    public const int MaxOrderNumberLength = 64;

    /// <summary>
    /// The prefix of every store key of an order, which keeps the plugin's keys apart from any other.
    /// </summary>
    private const string KeyPrefix = "lsq:order:";

    /// <summary>The number of values one hexadecimal digit takes.</summary>
    private const int HexDigits = 16;

    /// <summary>
    /// Gets the sixteen key prefixes that together cover every store key of an order: the prefix of the keys and one
    /// hexadecimal digit of the digest. Listing them one by one counts the keys without a listing of the whole store,
    /// which the host cuts off at a fixed number of keys.
    /// </summary>
    public static IReadOnlyList<string> KeyPartitions { get; } =
        Enumerable.Range(0, HexDigits).Select(digit => KeyPrefix + digit.ToString("x", CultureInfo.InvariantCulture))
            .ToList();

    /// <summary>
    /// Tells whether a text can be an order number: one to 64 characters, no control character and no space around it.
    /// </summary>
    /// <param name="orderNumber">The text; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it can be carried in the custom data and the store key.</returns>
    public static bool IsOrderNumber([NotNullWhen(true)] string? orderNumber)
    {
        return !string.IsNullOrEmpty(orderNumber)
            && orderNumber.Length <= MaxOrderNumberLength
            && !char.IsWhiteSpace(orderNumber[0])
            && !char.IsWhiteSpace(orderNumber[^1])
            && !orderNumber.Any(char.IsControl);
    }

    /// <summary>
    /// Builds the store key of an order number. The key is a digest of the number, so it has the characters and the
    /// length the store allows whatever the number holds, and two numbers never share a key.
    /// </summary>
    /// <param name="orderNumber">The host's order number, already checked by <see cref="IsOrderNumber"/>.</param>
    /// <returns>The key, 74 characters.</returns>
    /// <exception cref="ArgumentException"><paramref name="orderNumber"/> is not an order number.</exception>
    public static string StoreKey(string orderNumber)
    {
        if (!IsOrderNumber(orderNumber))
        {
            throw new ArgumentException("Not an order number.", nameof(orderNumber));
        }

        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(orderNumber));
        return KeyPrefix + Convert.ToHexString(digest).ToLowerInvariant();
    }
}
