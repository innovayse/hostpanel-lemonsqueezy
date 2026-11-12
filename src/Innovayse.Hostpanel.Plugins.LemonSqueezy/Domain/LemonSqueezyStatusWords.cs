using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// Reads the lower case, underscore separated words of Lemon Squeezy into this plugin's enums. A word is understood
/// only when it is exactly one of the words written out below, so nothing else is ever read as a status or an event,
/// and renaming a member of an enum cannot change the word it stands for.
/// </summary>
internal static class LemonSqueezyStatusWords
{
    /// <summary>The member of the order status for the exact word Lemon Squeezy sends.</summary>
    private static readonly IReadOnlyDictionary<string, LemonSqueezyOrderStatus> OrderWords =
        new Dictionary<string, LemonSqueezyOrderStatus>(StringComparer.Ordinal)
        {
            ["pending"] = LemonSqueezyOrderStatus.Pending,
            ["failed"] = LemonSqueezyOrderStatus.Failed,
            ["paid"] = LemonSqueezyOrderStatus.Paid,
            ["refunded"] = LemonSqueezyOrderStatus.Refunded,
            ["partial_refund"] = LemonSqueezyOrderStatus.PartialRefund,
            ["fraudulent"] = LemonSqueezyOrderStatus.Fraudulent,
        };

    /// <summary>The member of the webhook event for the exact event name Lemon Squeezy sends.</summary>
    private static readonly IReadOnlyDictionary<string, LemonSqueezyWebhookEvent> EventWords =
        new Dictionary<string, LemonSqueezyWebhookEvent>(StringComparer.Ordinal)
        {
            ["order_created"] = LemonSqueezyWebhookEvent.OrderCreated,
            ["order_refunded"] = LemonSqueezyWebhookEvent.OrderRefunded,
        };

    /// <summary>
    /// Reads an order status word such as <c>partial_refund</c>. The word must match exactly: a word with a different
    /// case, with spaces around it, with a sign, a number, or several words in a list is not understood, so a status
    /// Lemon Squeezy adds later never throws and never counts as success.
    /// </summary>
    /// <param name="raw">The status word as Lemon Squeezy sent it; may be <see langword="null"/>.</param>
    /// <returns>The member that names the word, or <see cref="LemonSqueezyOrderStatus.Unknown"/>.</returns>
    public static LemonSqueezyOrderStatus Order(string? raw)
    {
        return raw is not null && OrderWords.TryGetValue(raw, out var status)
            ? status
            : LemonSqueezyOrderStatus.Unknown;
    }

    /// <summary>Reads a webhook event name such as <c>order_created</c>, by the same exact match.</summary>
    /// <param name="raw">The event name as Lemon Squeezy sent it; may be <see langword="null"/>.</param>
    /// <returns>The member that names the event, or <see cref="LemonSqueezyWebhookEvent.Unknown"/>.</returns>
    public static LemonSqueezyWebhookEvent Event(string? raw)
    {
        return raw is not null && EventWords.TryGetValue(raw, out var name)
            ? name
            : LemonSqueezyWebhookEvent.Unknown;
    }
}
