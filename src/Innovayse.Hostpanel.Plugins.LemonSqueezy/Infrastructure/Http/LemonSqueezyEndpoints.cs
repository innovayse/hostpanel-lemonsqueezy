using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Http;

/// <summary>The addresses of the Lemon Squeezy API this plugin calls.</summary>
internal static class LemonSqueezyEndpoints
{
    /// <summary>The address of the API, which both modes use; the key decides the mode.</summary>
    public const string BaseAddress = "https://" + LemonSqueezyHosts.ApiHost;

    /// <summary>The path that creates a checkout.</summary>
    public const string Checkouts = "/v1/checkouts";

    /// <summary>Builds the path of one checkout.</summary>
    /// <param name="checkoutId">The checkout id.</param>
    /// <returns>The path.</returns>
    public static string Checkout(string checkoutId)
    {
        return Checkouts + "/" + Uri.EscapeDataString(checkoutId);
    }

    /// <summary>Builds the path of one order.</summary>
    /// <param name="orderId">The order id.</param>
    /// <returns>The path.</returns>
    public static string Order(string orderId)
    {
        return "/v1/orders/" + Uri.EscapeDataString(orderId);
    }

    /// <summary>Builds the path that refunds one order.</summary>
    /// <param name="orderId">The order id.</param>
    /// <returns>The path.</returns>
    public static string OrderRefund(string orderId)
    {
        return Order(orderId) + "/refund";
    }

    /// <summary>Builds the path of one store.</summary>
    /// <param name="storeId">The store id.</param>
    /// <returns>The path.</returns>
    public static string Store(string storeId)
    {
        return "/v1/stores/" + Uri.EscapeDataString(storeId);
    }

    /// <summary>Builds the path of one variant.</summary>
    /// <param name="variantId">The variant id.</param>
    /// <returns>The path.</returns>
    public static string Variant(string variantId)
    {
        return "/v1/variants/" + Uri.EscapeDataString(variantId);
    }
}
