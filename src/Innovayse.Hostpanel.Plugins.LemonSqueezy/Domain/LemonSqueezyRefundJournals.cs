using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// The key and the text of the journal of a refund. The journal is kept under the order it refunds, not under the
/// payment attempt, so a refund never depends on the record the webhook wrote. It holds the digest of the refund id,
/// the amount and the expected total of the refund that was started last, separated by semicolons. The store itself
/// belongs to the host.
/// </summary>
internal static class LemonSqueezyRefundJournals
{
    /// <summary>The prefix of every journal key, which keeps the journals apart from the plugin's other keys.</summary>
    private const string KeyPrefix = "lsq:refund:";

    /// <summary>The character that separates the parts of a stored journal.</summary>
    private const char Separator = ';';

    /// <summary>The number of parts of a stored journal.</summary>
    private const int Parts = 3;

    /// <summary>The number of hexadecimal digits of a SHA-256 digest.</summary>
    private const int DigestLength = 64;

    /// <summary>
    /// Gets the nine key prefixes that together cover every journal key: the prefix of the keys and one first digit of
    /// the order id (an order id has no leading zero). Listing them one by one counts the keys without a listing of the
    /// whole store, which the host cuts off at a fixed number of keys.
    /// </summary>
    public static IReadOnlyList<string> KeyPartitions { get; } =
        Enumerable.Range(1, 9).Select(digit => KeyPrefix + digit.ToString(CultureInfo.InvariantCulture)).ToList();

    /// <summary>Builds the store key of the journal of an order.</summary>
    /// <param name="orderId">The Lemon Squeezy order id.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentException"><paramref name="orderId"/> is not an order id.</exception>
    public static string Key(string orderId)
    {
        if (LemonSqueezyIdentifiers.ReadNumber(orderId) is null)
        {
            throw new ArgumentException("Not an order id.", nameof(orderId));
        }

        return KeyPrefix + orderId;
    }

    /// <summary>Writes a journal.</summary>
    /// <param name="journal">The journal.</param>
    /// <returns>The text to store.</returns>
    public static string Write(LemonSqueezyRefundStart journal)
    {
        return string.Join(
            Separator,
            journal.RefundKey,
            journal.AmountMinor.ToString(CultureInfo.InvariantCulture),
            journal.ExpectedTotalMinor.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Reads a stored journal.</summary>
    /// <param name="stored">The stored text; may be <see langword="null"/>.</param>
    /// <returns>
    /// The journal, or <see langword="null"/> when nothing is stored or the text is not one this plugin wrote.
    /// </returns>
    public static LemonSqueezyRefundStart? Read(string? stored)
    {
        var parts = (stored ?? string.Empty).Split(Separator);
        return parts.Length == Parts
            && parts[0].Length == DigestLength
            && parts[0].All(c => char.IsAsciiHexDigitLower(c) || char.IsAsciiDigit(c))
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var expectedTotal)
            ? new LemonSqueezyRefundStart(parts[0], amount, expectedTotal)
            : null;
    }

    /// <summary>
    /// Reads the journal that earlier releases kept inside the record of the payment attempt, written as
    /// <c>orderId;refundKey;amount;expectedTotal</c>. This is a compatibility read. A refund that was in flight when
    /// the plugin was upgraded has its only trace there, and ignoring it would send the refund a second time.
    /// </summary>
    /// <param name="stored">The stored text of the record; may be <see langword="null"/>.</param>
    /// <param name="orderId">The order the journal must belong to.</param>
    /// <returns>
    /// The journal, or <see langword="null"/> when the text is not a record of an earlier release with a journal of
    /// that order.
    /// </returns>
    public static LemonSqueezyRefundStart? ReadLegacy(string? stored, string orderId)
    {
        var parts = (stored ?? string.Empty).Split(Separator);
        return parts.Length == Parts + 1 && parts[0] == orderId
            ? Read(string.Join(Separator, parts.Skip(1)))
            : null;
    }

    /// <summary>
    /// Makes the key of a refund from the host's refund id. The id is hashed, so the journal has the same shape
    /// whatever the id holds, and it never contains the separator.
    /// </summary>
    /// <param name="refundId">The host's stable refund id.</param>
    /// <returns>The SHA-256 of the id as lower case hexadecimal, 64 characters.</returns>
    public static string RefundKey(string refundId)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refundId))).ToLowerInvariant();
    }
}
