using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// Writes and reads the text the plugin stores for a payment attempt: the order id alone, or the order id, the digest
/// of the refund id, the amount and the expected total of a refund that was started, separated by semicolons. The
/// store itself belongs to the host.
/// </summary>
internal static class LemonSqueezyOrderRecords
{
    /// <summary>The character that separates the parts of a stored record.</summary>
    private const char Separator = ';';

    /// <summary>The number of parts of a record that carries a refund.</summary>
    private const int RefundParts = 4;

    /// <summary>The number of hexadecimal digits of a SHA-256 digest.</summary>
    private const int DigestLength = 64;

    /// <summary>Writes a record.</summary>
    /// <param name="record">The record.</param>
    /// <returns>The text to store.</returns>
    public static string Write(LemonSqueezyOrderRecord record)
    {
        return record.Refund is { } refund
            ? string.Join(
                Separator,
                record.OrderId,
                refund.RefundKey,
                refund.AmountMinor.ToString(CultureInfo.InvariantCulture),
                refund.ExpectedTotalMinor.ToString(CultureInfo.InvariantCulture))
            : record.OrderId;
    }

    /// <summary>Reads a stored record.</summary>
    /// <param name="stored">The stored text; may be <see langword="null"/>.</param>
    /// <returns>
    /// The record, or <see langword="null"/> when nothing is stored or the text is not one this plugin wrote.
    /// </returns>
    public static LemonSqueezyOrderRecord? Read(string? stored)
    {
        var parts = (stored ?? string.Empty).Split(Separator);
        if (LemonSqueezyIdentifiers.ReadNumber(parts[0]) is null)
        {
            return null;
        }

        if (parts.Length == 1)
        {
            return new LemonSqueezyOrderRecord(parts[0], null);
        }

        return parts.Length == RefundParts
            && parts[1].Length == DigestLength
            && parts[1].All(c => char.IsAsciiHexDigitLower(c) || char.IsAsciiDigit(c))
            && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            && long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var expectedTotal)
            ? new LemonSqueezyOrderRecord(parts[0], new LemonSqueezyRefundStart(parts[1], amount, expectedTotal))
            : null;
    }

    /// <summary>
    /// Makes the key of a refund from the host's refund id. The id is hashed, so the record has the same shape
    /// whatever the id holds, and it never contains the separator.
    /// </summary>
    /// <param name="refundId">The host's stable refund id.</param>
    /// <returns>The SHA-256 of the id as lower case hexadecimal, 64 characters.</returns>
    public static string RefundKey(string refundId)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refundId))).ToLowerInvariant();
    }
}
