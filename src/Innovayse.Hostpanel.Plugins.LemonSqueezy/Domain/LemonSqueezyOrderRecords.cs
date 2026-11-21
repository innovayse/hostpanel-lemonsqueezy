namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// Writes and reads the text the plugin stores for a payment attempt: the id of the order. The store itself belongs to
/// the host.
/// </summary>
internal static class LemonSqueezyOrderRecords
{
    /// <summary>The character that separates the parts of a record written by earlier releases.</summary>
    private const char Separator = ';';

    /// <summary>Writes a record.</summary>
    /// <param name="record">The record.</param>
    /// <returns>The text to store.</returns>
    public static string Write(LemonSqueezyOrderRecord record)
    {
        return record.OrderId;
    }

    /// <summary>Reads a stored record.</summary>
    /// <param name="stored">The stored text; may be <see langword="null"/>.</param>
    /// <returns>
    /// The record, or <see langword="null"/> when nothing is stored or the text is not an order id. A record that an
    /// earlier release wrote with a refund in flight (the order id followed by the journal) reads as its order, so the
    /// record is not written over and the journal is not lost.
    /// </returns>
    public static LemonSqueezyOrderRecord? Read(string? stored)
    {
        if (stored is null)
        {
            return null;
        }

        var orderId = stored.Split(Separator)[0];
        var plain = stored.Length == orderId.Length;
        return LemonSqueezyIdentifiers.ReadNumber(orderId) is not null
            && (plain || LemonSqueezyRefundJournals.ReadLegacy(stored, orderId) is not null)
            ? new LemonSqueezyOrderRecord(orderId)
            : null;
    }
}
