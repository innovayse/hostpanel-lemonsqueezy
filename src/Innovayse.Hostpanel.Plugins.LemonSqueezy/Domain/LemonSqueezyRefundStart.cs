namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// The journal of a refund: written under the order (<see cref="LemonSqueezyRefundJournals"/>) before the refund is
/// sent, so a retry that finds the order unchanged still knows the refund may have been sent.
/// </summary>
/// <param name="RefundKey">
/// The digest of the host's refund id, see <see cref="LemonSqueezyRefundJournals.RefundKey"/>.
/// </param>
/// <param name="AmountMinor">The amount of the refund in cents.</param>
/// <param name="ExpectedTotalMinor">
/// The total refunded on the order once this refund is done, in cents: the order shows the refund when its refunded
/// total reaches it.
/// </param>
internal sealed record LemonSqueezyRefundStart(string RefundKey, long AmountMinor, long ExpectedTotalMinor);
