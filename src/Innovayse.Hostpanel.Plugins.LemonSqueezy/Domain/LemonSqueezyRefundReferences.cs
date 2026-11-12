using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// Builds the reference a refund is answered with. The Lemon Squeezy API answers a refund with the order, not with a
/// refund of its own, so there is no refund id to return. The reference is made from what the answer does carry: the
/// order and the total refunded on it once this refund is done. That total is the refunded amount the host already
/// recorded plus this refund, which the host repeats on every retry, so a retry gets the same reference as the first
/// call.
/// </summary>
internal static class LemonSqueezyRefundReferences
{
    /// <summary>The prefix of every reference, so a reference is recognisable as this plugin's.</summary>
    private const string Prefix = "lsq-refund";

    /// <summary>Builds the reference of a refund.</summary>
    /// <param name="orderId">The Lemon Squeezy order id.</param>
    /// <param name="refundedTotalMinor">The total refunded on the order once this refund is done, in cents.</param>
    /// <returns>The reference.</returns>
    public static string For(string orderId, long refundedTotalMinor)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Prefix}-{orderId}-{refundedTotalMinor}");
    }
}
