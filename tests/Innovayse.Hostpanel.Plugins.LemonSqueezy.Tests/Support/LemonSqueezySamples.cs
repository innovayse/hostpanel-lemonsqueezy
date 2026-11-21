using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Host;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>
/// Synthetic answers and deliveries of Lemon Squeezy, written the way the API documents them. Every value that a test
/// may want to break is a raw JSON fragment, so a test can make it missing, a string, a fraction or anything else.
/// </summary>
internal static class LemonSqueezySamples
{
    /// <summary>The id of the sample checkout, a UUID.</summary>
    public const string CheckoutId = "5e8b546c-c561-4a2c-a586-40c18bb2a195";

    /// <summary>The id of another checkout, which a wrong answer may carry.</summary>
    public const string OtherCheckoutId = "9c1d3f7a-2b4e-4d6a-8f10-3a5b7c9d1e2f";

    /// <summary>The id of the sample order.</summary>
    public const string OrderId = "1234";

    /// <summary>The id of another order.</summary>
    public const string OtherOrderId = "5678";

    /// <summary>The id of the test mode store of the harness.</summary>
    public const long StoreId = 77;

    /// <summary>The id of the test mode variant of the harness.</summary>
    public const long VariantId = 88;

    /// <summary>The host order number of the sample payment.</summary>
    public const string OrderNumber = "INV-1001";

    /// <summary>The amount of the sample payment, in cents.</summary>
    public const long AmountMinor = 2500;

    /// <summary>
    /// The signing secret of the webhook the harness is configured with; tests assert it never leaks.
    /// </summary>
    public const string WebhookSecret = "whsec-SyntheticSecretValue01";

    /// <summary>The address of the hosted checkout page the sample checkout carries.</summary>
    public const string CheckoutUrl =
        "https://synthetic-store.lemonsqueezy.com/checkout/custom/" + CheckoutId + "?signature=abc123";

    /// <summary>The custom data of a checkout made through the plugin, as a JSON object.</summary>
    public const string OwnCustom = "{\"hostpanel_order\":\"" + OrderNumber + "\"}";

    /// <summary>When the sample checkout expires: 24 hours after the clock of the harness starts.</summary>
    public const string ExpiresAt = "\"2026-11-13T10:00:00.000000Z\"";

    /// <summary>Builds the answer of a checkout read or create, as a JSON:API document.</summary>
    /// <param name="id">The checkout id as a raw JSON fragment.</param>
    /// <param name="type">The resource type.</param>
    /// <param name="storeId">The store id as a raw JSON fragment.</param>
    /// <param name="variantId">The variant id as a raw JSON fragment.</param>
    /// <param name="customPrice">The custom price as a raw JSON fragment.</param>
    /// <param name="testMode">The test mode flag as a raw JSON fragment.</param>
    /// <param name="expiresAt">The expiry as a raw JSON fragment.</param>
    /// <param name="url">The checkout page address as a raw JSON fragment.</param>
    /// <param name="custom">The custom data as a raw JSON fragment.</param>
    /// <returns>The JSON text.</returns>
    public static string Checkout(
        string id = "\"" + CheckoutId + "\"",
        string type = "checkouts",
        string storeId = "77",
        string variantId = "88",
        string customPrice = "2500",
        string testMode = "true",
        string expiresAt = ExpiresAt,
        string url = "\"" + CheckoutUrl + "\"",
        string custom = OwnCustom)
    {
        return "{\"jsonapi\":{\"version\":\"1.0\"},\"data\":{\"type\":\"" + type + "\",\"id\":" + id
            + ",\"attributes\":{\"store_id\":" + storeId + ",\"variant_id\":" + variantId
            + ",\"custom_price\":" + customPrice
            + ",\"product_options\":{\"name\":\"\",\"redirect_url\":\"https://panel.example.test/return\"}"
            + ",\"checkout_data\":{\"email\":\"\",\"custom\":" + custom + "}"
            + ",\"expires_at\":" + expiresAt + ",\"test_mode\":" + testMode + ",\"url\":" + url + "}}}";
    }

    /// <summary>Builds the answer of an order read or refund, as a JSON:API document.</summary>
    /// <param name="id">The order id as a raw JSON fragment.</param>
    /// <param name="type">The resource type.</param>
    /// <param name="storeId">The store id as a raw JSON fragment.</param>
    /// <param name="currency">The currency as a raw JSON fragment.</param>
    /// <param name="total">The total as a raw JSON fragment.</param>
    /// <param name="refunded">The refunded amount as a raw JSON fragment.</param>
    /// <param name="status">The status as a raw JSON fragment.</param>
    /// <param name="testMode">The test mode flag as a raw JSON fragment.</param>
    /// <param name="subtotal">The subtotal, before tax, as a raw JSON fragment.</param>
    /// <param name="taxInclusive">Whether the tax is inside the price, as a raw JSON fragment.</param>
    /// <returns>The JSON text.</returns>
    public static string Order(
        string id = "\"" + OrderId + "\"",
        string type = "orders",
        string storeId = "77",
        string currency = "\"USD\"",
        string total = "2500",
        string refunded = "0",
        string status = "\"paid\"",
        string testMode = "true",
        string subtotal = "2500",
        string taxInclusive = "true")
    {
        return "{\"jsonapi\":{\"version\":\"1.0\"},\"data\":{\"type\":\"" + type + "\",\"id\":" + id
            + ",\"attributes\":{\"store_id\":" + storeId + ",\"customer_id\":1,\"currency\":" + currency
            + ",\"subtotal\":" + subtotal + ",\"tax\":0,\"total\":" + total + ",\"refunded_amount\":" + refunded
            + ",\"tax_inclusive\":" + taxInclusive
            + ",\"status\":" + status + ",\"refunded\":false,\"test_mode\":" + testMode + "}}}";
    }

    /// <summary>Builds the answer of a store read, as a JSON:API document.</summary>
    /// <param name="id">The store id as a raw JSON fragment.</param>
    /// <param name="currency">The currency as a raw JSON fragment.</param>
    /// <returns>The JSON text.</returns>
    public static string Store(string id = "\"77\"", string currency = "\"USD\"")
    {
        return "{\"jsonapi\":{\"version\":\"1.0\"},\"data\":{\"type\":\"stores\",\"id\":" + id
            + ",\"attributes\":{\"name\":\"Synthetic store\",\"currency\":" + currency + "}}}";
    }

    /// <summary>Builds the answer of a variant read, as a JSON:API document.</summary>
    /// <param name="id">The variant id as a raw JSON fragment.</param>
    /// <returns>The JSON text.</returns>
    public static string Variant(string id = "\"88\"")
    {
        return "{\"jsonapi\":{\"version\":\"1.0\"},\"data\":{\"type\":\"variants\",\"id\":" + id
            + ",\"attributes\":{\"name\":\"Synthetic variant\",\"status\":\"published\"}}}";
    }

    /// <summary>Builds the body of a failure answer.</summary>
    /// <param name="title">The error title.</param>
    /// <param name="pointer">The source pointer, or <see langword="null"/> for none.</param>
    /// <returns>The JSON text.</returns>
    public static string Error(string title, string? pointer = null)
    {
        var source = pointer is null ? string.Empty : ",\"source\":{\"pointer\":\"" + pointer + "\"}";
        return "{\"jsonapi\":{\"version\":\"1.0\"},\"errors\":[{\"detail\":\"FREE-TEXT-DETAIL\","
            + "\"status\":\"422\",\"title\":\"" + title + "\"" + source + "}]}";
    }

    /// <summary>Builds the body of an order webhook.</summary>
    /// <param name="eventName">The event name as a raw JSON fragment.</param>
    /// <param name="metaTestMode">The test mode flag of <c>meta</c> as a raw JSON fragment.</param>
    /// <param name="type">The resource type.</param>
    /// <param name="id">The order id as a raw JSON fragment.</param>
    /// <param name="storeId">The store id as a raw JSON fragment.</param>
    /// <param name="status">The order status as a raw JSON fragment.</param>
    /// <param name="custom">The custom data as a raw JSON fragment.</param>
    /// <returns>The JSON text.</returns>
    public static string Webhook(
        string eventName = "\"order_created\"",
        string metaTestMode = "true",
        string type = "orders",
        string id = "\"" + OrderId + "\"",
        string storeId = "77",
        string status = "\"paid\"",
        string custom = OwnCustom)
    {
        return "{\"meta\":{\"test_mode\":" + metaTestMode + ",\"event_name\":" + eventName
            + ",\"custom_data\":" + custom + "},\"data\":{\"type\":\"" + type + "\",\"id\":" + id
            + ",\"attributes\":{\"store_id\":" + storeId + ",\"status\":" + status
            + ",\"total\":2500,\"currency\":\"USD\"}}}";
    }

    /// <summary>
    /// Signs a body the way Lemon Squeezy does: the lower case hexadecimal HMAC SHA-256 of the bytes, with the secret.
    /// It is written out here so that the tests do not check the plugin against its own code.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="secret">The signing secret.</param>
    /// <returns>The signature.</returns>
    public static string Sign(string body, string secret = WebhookSecret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
    }

    /// <summary>Builds the call the host forwards for a delivery.</summary>
    /// <param name="body">The request body.</param>
    /// <param name="signature">The <c>X-Signature</c> header value, or <see langword="null"/> to send none.</param>
    /// <param name="area">The area the call came through.</param>
    /// <param name="route">The declared route that matched.</param>
    /// <param name="headerName">The name of the signature header, as the host forwards it.</param>
    /// <param name="host">The host facts the call carries, or <see langword="null"/> for a plain host.</param>
    /// <returns>The call.</returns>
    public static PluginCall Delivery(
        string body,
        string? signature,
        PluginArea area = PluginArea.Callback,
        string route = "/webhook",
        string headerName = "X-Signature",
        IPluginHostApi? host = null)
    {
        var headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        if (signature is not null)
        {
            headers[headerName] = [signature];
        }

        return new PluginCall
        {
            Area = area,
            Method = PluginRouteMethod.Post,
            Route = route,
            Language = "en",
            Caller = new PluginCaller { UserRef = "callback" },
            Host = host ?? new FakePluginHost(),
            Store = new FakePluginStore(),
            Headers = headers,
            Body = Encoding.UTF8.GetBytes(body),
            ContentType = "application/json",
        };
    }

    /// <summary>Builds the call of a signed delivery.</summary>
    /// <param name="body">The request body, signed with the secret of the harness.</param>
    /// <param name="host">The host facts the call carries, or <see langword="null"/> for a plain host.</param>
    /// <returns>The call.</returns>
    public static PluginCall SignedDelivery(string body, IPluginHostApi? host = null)
    {
        return Delivery(body, Sign(body), host: host);
    }

    /// <summary>Reads the <c>id</c> of a document, to check what a test sent on.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The value of <c>data.id</c>.</returns>
    public static string? DataId(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("data").GetProperty("id").GetString();
    }
}
