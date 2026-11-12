namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

/// <summary>
/// What the plugin knows about a checkout that has no usable order, reported as the raw status of a payment. The member
/// names are the reported words. Values start at 1 and a number is never reused for another state.
/// </summary>
internal enum LemonSqueezyCheckoutState
{
    /// <summary>The answer cannot be trusted, so nothing is known about the payment.</summary>
    Unknown = 1,

    /// <summary>The checkout exists and no order for it has been recorded yet.</summary>
    AwaitingOrder = 2,

    /// <summary>The checkout expired, and the time a late webhook may take has passed, without an order.</summary>
    Expired = 3,

    /// <summary>Lemon Squeezy says it does not know the checkout.</summary>
    NotFound = 4,
}
