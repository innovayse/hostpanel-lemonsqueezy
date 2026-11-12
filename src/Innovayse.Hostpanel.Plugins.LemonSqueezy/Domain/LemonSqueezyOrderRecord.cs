namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>What the plugin keeps in its store for one payment attempt.</summary>
/// <param name="OrderId">The id of the Lemon Squeezy order the webhook recorded.</param>
/// <param name="Refund">
/// The refund that was started on the order and not shown to have failed, or <see langword="null"/> for none.
/// </param>
internal sealed record LemonSqueezyOrderRecord(string OrderId, LemonSqueezyRefundStart? Refund);
