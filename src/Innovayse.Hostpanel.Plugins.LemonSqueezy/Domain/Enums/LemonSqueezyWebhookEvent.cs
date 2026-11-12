namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

/// <summary>
/// The webhook events this plugin acts on, read from the exact event names Lemon Squeezy documents. Values start at 1
/// and a number is never reused for another event.
/// </summary>
internal enum LemonSqueezyWebhookEvent
{
    /// <summary>An event this plugin does not act on, or no event name at all.</summary>
    Unknown = 1,

    /// <summary>An order was placed (<c>order_created</c>).</summary>
    OrderCreated = 2,

    /// <summary>An order was refunded in full or in part (<c>order_refunded</c>).</summary>
    OrderRefunded = 3,
}
