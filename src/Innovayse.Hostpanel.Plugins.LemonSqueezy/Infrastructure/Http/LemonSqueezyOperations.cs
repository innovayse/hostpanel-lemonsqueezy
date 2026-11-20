namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Http;

/// <summary>The names of the calls this plugin makes, used in messages and in log lines.</summary>
internal static class LemonSqueezyOperations
{
    /// <summary>Creating a checkout.</summary>
    public const string CreateCheckout = "create checkout";

    /// <summary>Reading a checkout.</summary>
    public const string GetCheckout = "get checkout";

    /// <summary>Reading an order.</summary>
    public const string GetOrder = "get order";

    /// <summary>Refunding an order.</summary>
    public const string RefundOrder = "refund order";

    /// <summary>Reading a store.</summary>
    public const string GetStore = "get store";

    /// <summary>Reading a variant.</summary>
    public const string GetVariant = "get variant";
}
