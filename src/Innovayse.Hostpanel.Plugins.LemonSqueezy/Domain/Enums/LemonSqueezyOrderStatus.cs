namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

/// <summary>
/// The status of a Lemon Squeezy order, read from the exact words the API documents. Values start at 1 and a number is
/// never reused for another status; the member names are what the plugin reports as the raw status, so a word from the
/// vendor is never repeated in a report.
/// </summary>
internal enum LemonSqueezyOrderStatus
{
    /// <summary>A word this plugin does not know, or no word at all. It is never read as success.</summary>
    Unknown = 1,

    /// <summary>The order is placed and not settled yet (<c>pending</c>).</summary>
    Pending = 2,

    /// <summary>The payment failed (<c>failed</c>).</summary>
    Failed = 3,

    /// <summary>The order is paid (<c>paid</c>).</summary>
    Paid = 4,

    /// <summary>The order is refunded in full (<c>refunded</c>).</summary>
    Refunded = 5,

    /// <summary>The order is refunded in part (<c>partial_refund</c>).</summary>
    PartialRefund = 6,

    /// <summary>Lemon Squeezy judged the order fraudulent (<c>fraudulent</c>).</summary>
    Fraudulent = 7,
}
