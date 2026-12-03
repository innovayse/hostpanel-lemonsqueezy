using System.Globalization;
using System.Text.Json;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Http;

/// <summary>
/// Builds the JSON:API request bodies of the calls this plugin makes, from the records of the plugin.
/// </summary>
internal static class LemonSqueezyRequests
{
    /// <summary>The resource type of a checkout.</summary>
    public const string CheckoutsType = "checkouts";

    /// <summary>The resource type of an order.</summary>
    public const string OrdersType = "orders";

    /// <summary>The resource type of a store.</summary>
    public const string StoresType = "stores";

    /// <summary>The resource type of a variant.</summary>
    public const string VariantsType = "variants";

    /// <summary>The format of the expiry: an ISO 8601 time in UTC, to the second.</summary>
    private const string ExpiryFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    /// <summary>Builds the body that creates a checkout.</summary>
    /// <param name="order">What the checkout is created from.</param>
    /// <returns>The JSON text.</returns>
    public static string CreateCheckout(LemonSqueezyCheckoutOrder order)
    {
        var body = new LemonSqueezyCheckoutRequestWire(
            new LemonSqueezyCheckoutRequestDataWire(
                CheckoutsType,
                new LemonSqueezyCheckoutRequestAttributesWire(
                    order.AmountMinor,
                    new LemonSqueezyProductOptionsWire(order.ProductName, order.ReturnUrl, [order.VariantId]),
                    new LemonSqueezyCheckoutOptionsWire(Discount: false, Locale: order.Locale),
                    new LemonSqueezyCustomDataWire(
                        new Dictionary<string, string> { [LemonSqueezyOrderLink.CustomDataKey] = order.OrderNumber },
                        order.PayerEmail,
                        order.PayerName,
                        order.BillingCountry is { } country ? new LemonSqueezyBillingAddressWire(country) : null),
                    order.ExpiresAt.UtcDateTime.ToString(ExpiryFormat, CultureInfo.InvariantCulture),
                    order.TestMode),
                new LemonSqueezyCheckoutRelationshipsWire(
                    Relationship(StoresType, order.StoreId),
                    Relationship(VariantsType, order.VariantId))));
        return JsonSerializer.Serialize(body, LemonSqueezyJson.Options);
    }

    /// <summary>Builds the body that refunds an order.</summary>
    /// <param name="orderId">The order id.</param>
    /// <param name="amountMinor">The amount to refund, in cents.</param>
    /// <returns>The JSON text.</returns>
    public static string RefundOrder(string orderId, long amountMinor)
    {
        var body = new LemonSqueezyRefundRequestWire(
            new LemonSqueezyRefundRequestDataWire(
                OrdersType, orderId, new LemonSqueezyRefundRequestAttributesWire(amountMinor)));
        return JsonSerializer.Serialize(body, LemonSqueezyJson.Options);
    }

    /// <summary>Builds a relationship that points at a resource.</summary>
    /// <param name="type">The resource type.</param>
    /// <param name="id">The resource id.</param>
    /// <returns>The relationship.</returns>
    private static LemonSqueezyRelationshipWire Relationship(string type, long id)
    {
        return new LemonSqueezyRelationshipWire(
            new LemonSqueezyResourceIdentifierWire(type, id.ToString(CultureInfo.InvariantCulture)));
    }
}
