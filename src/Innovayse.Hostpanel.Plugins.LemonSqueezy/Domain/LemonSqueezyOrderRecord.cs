namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>What the plugin keeps in its store for one payment attempt: the order the webhook recorded.</summary>
/// <param name="OrderId">The id of the Lemon Squeezy order the webhook recorded.</param>
internal sealed record LemonSqueezyOrderRecord(string OrderId);
