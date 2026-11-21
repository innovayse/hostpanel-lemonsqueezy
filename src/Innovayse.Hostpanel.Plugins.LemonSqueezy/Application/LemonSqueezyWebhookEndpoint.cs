using System.Net;
using System.Net.Mime;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Host;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;

/// <summary>
/// Receives the Lemon Squeezy webhook the host forwards to the plugin's callback route. It changes one thing only: it
/// records which order belongs to a checkout of this plugin. It never decides the state of a payment: that is the
/// host's read of <see cref="LemonSqueezyPaymentGateway.GetStatusAsync(string, CancellationToken)"/>, which reads the
/// order from the API. When the host offers <see cref="IPluginHostPaymentApi"/>, a newly recorded order also asks the
/// host to do that read now (<see cref="IPluginHostPaymentApi.RequestOrderReadAsync"/>); the host may ignore the
/// request, and its polling settles the payment either way.
/// </summary>
/// <remarks>
/// Nothing is written before the delivery has passed verification: the signature must be the HMAC SHA-256 of the raw
/// body made with the signing secret, and the delivery must be an order of the configured store and mode. An unsigned
/// request therefore can never fill the plugin's store. An order that was not made through a checkout of this plugin is
/// acknowledged and not recorded, so the other orders of the store never use up the store of the plugin. Lemon Squeezy
/// retries a delivery that is not answered 200, so an event the plugin does not act on is still acknowledged, and only
/// a delivery that fails verification, or reaches a plugin with no usable secret, is refused with 400. A delivery that
/// cannot be recorded because the store fails (it is full, for one) is answered 503, so Lemon Squeezy
/// delivers it again; its retries last a few minutes, so a store that stays full loses the record of that order.
/// </remarks>
internal sealed class LemonSqueezyWebhookEndpoint
{
    /// <summary>
    /// The callback path declared in <c>plugin.json</c> under <c>api.callbacks</c>; the host serves it at
    /// <c>/api/plugins/lemonsqueezy/callback/webhook</c>.
    /// </summary>
    public const string Route = "/webhook";

    /// <summary>The name of the header that carries the signature.</summary>
    public const string SignatureHeader = "X-Signature";

    /// <summary>
    /// The most bytes a delivery body may have. It is the plugin's own bound, far above the few kilobytes an order
    /// payload takes, and it is checked before the body is hashed or read as JSON, so a request nobody has verified yet
    /// cannot make the plugin work on an arbitrarily large document.
    /// </summary>
    public const int MaxBodyBytes = 256 * 1024;

    /// <summary>The resource type of the order a delivery carries.</summary>
    private const string OrdersType = "orders";

    /// <summary>The media type of every answer: Lemon Squeezy reads only the status.</summary>
    private const string TextPlain = MediaTypeNames.Text.Plain + "; charset=utf-8";

    /// <summary>The body of an accepted delivery.</summary>
    private const string Acknowledged = "ok";

    /// <summary>
    /// The body of a delivery that failed verification; it names nothing about why, so it teaches nothing.
    /// </summary>
    private const string Refused = "Invalid webhook";

    /// <summary>
    /// The body answered when the plugin has no store, mode or signing secret and so can verify nothing.
    /// </summary>
    private const string NotConfigured = "Webhook is not configured";

    /// <summary>The body answered when the plugin cannot record the order for now.</summary>
    private const string StoreUnavailable = "Try again later";

    /// <summary>The error code of the problem answered for a call that is not the declared route.</summary>
    private const string RouteNotFoundCode = "route_not_found";

    /// <summary>
    /// The store, mode and currency of the configured mode, or null when the settings cannot be used.
    /// </summary>
    private readonly LemonSqueezyEnvironment? _environment;

    /// <summary>The signing secret of the webhook, or null when none is saved; never written to a log.</summary>
    private readonly string? _secret;

    /// <summary>Reads the body of the delivery.</summary>
    private readonly ILemonSqueezyWebhookReader _reader;

    /// <summary>Keeps the orders of the checkouts.</summary>
    private readonly LemonSqueezyOrderStore _orders;

    /// <summary>Structured logger; it never receives a header, a body or the secret.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="LemonSqueezyWebhookEndpoint"/> class.</summary>
    /// <param name="environment">The store, mode and currency of the configured mode, or null when unusable.</param>
    /// <param name="secret">The signing secret of the webhook, or null when none is saved.</param>
    /// <param name="reader">Reads the body of a delivery.</param>
    /// <param name="orders">Keeps the orders of the checkouts.</param>
    /// <param name="logger">Structured logger.</param>
    public LemonSqueezyWebhookEndpoint(
        LemonSqueezyEnvironment? environment,
        string? secret,
        ILemonSqueezyWebhookReader reader,
        LemonSqueezyOrderStore orders,
        ILogger logger)
    {
        _environment = environment;
        _secret = secret;
        _reader = reader;
        _orders = orders;
        _logger = logger;
    }

    /// <summary>Answers one delivery.</summary>
    /// <param name="call">The callback call the host forwarded: raw body and headers.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// A raw reply: 200 for an accepted delivery, 400 for a refused one, 503 when the order cannot be
    /// recorded now.
    /// </returns>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);

        if (call.Area != PluginArea.Callback || call.Method != PluginRouteMethod.Post || call.Route != Route)
        {
            // The host only forwards declared callback routes; this guards a call made some other way.
            return PluginReply.Problem((int)HttpStatusCode.NotFound, RouteNotFoundCode);
        }

        if (_environment is not { } environment || _secret is not { } secret)
        {
            _logger.LogWarning(
                "A Lemon Squeezy webhook arrived but the plugin has no usable store, mode and signing secret, so it "
                + "cannot be verified");
            return Text(HttpStatusCode.BadRequest, NotConfigured);
        }

        if (call.Body.Length > MaxBodyBytes)
        {
            _logger.LogWarning(
                "A Lemon Squeezy webhook was refused: its body is larger than the {Limit} bytes allowed", MaxBodyBytes);
            return Text(HttpStatusCode.BadRequest, Refused);
        }

        if (!LemonSqueezyWebhookSignature.IsValid(call.Body.Span, SingleHeader(call, SignatureHeader), secret))
        {
            _logger.LogWarning("A Lemon Squeezy webhook was refused: its signature is missing or does not match");
            return Text(HttpStatusCode.BadRequest, Refused);
        }

        var delivery = _reader.Read(call.Body.Span);
        if (delivery is null)
        {
            _logger.LogWarning("A signed Lemon Squeezy webhook was refused: its body is not a delivery");
            return Text(HttpStatusCode.BadRequest, Refused);
        }

        var name = LemonSqueezyStatusWords.Event(delivery.EventName);
        if (name == LemonSqueezyWebhookEvent.Unknown)
        {
            // Not an event this plugin acts on. Acknowledged, or Lemon Squeezy would deliver it again.
            return Text(HttpStatusCode.OK, Acknowledged);
        }

        if (delivery.OrderId is not { } orderId || !IsOrderOf(delivery, orderId, environment))
        {
            _logger.LogWarning(
                "A signed Lemon Squeezy webhook was refused: it is not an order of the configured store and "
                + "{Mode} mode",
                LemonSqueezyModes.NameOf(environment.Mode));
            return Text(HttpStatusCode.BadRequest, Refused);
        }

        if (!LemonSqueezyOrderLink.IsOrderNumber(delivery.OrderNumber))
        {
            // An order that was not made through a checkout of this plugin: none of its business.
            return Text(HttpStatusCode.OK, Acknowledged);
        }

        bool recordedNewOrder;
        try
        {
            recordedNewOrder = await ApplyAsync(
                name, LemonSqueezyStatusWords.Order(delivery.Status), delivery.OrderNumber, orderId, ct);
        }
        catch (PluginStoreQuotaException)
        {
            // The store refuses a write only when it holds the most keys it may. A fault of the plugin's own code, or
            // any other failure of the host's store, is not caught here.
            _logger.LogWarning("A Lemon Squeezy order could not be recorded: the plugin store is full");
            return Text(HttpStatusCode.ServiceUnavailable, StoreUnavailable);
        }

        if (recordedNewOrder && call.Host is IPluginHostPaymentApi payments)
        {
            await RequestReadAsync(payments, delivery.OrderNumber, ct);
        }

        return Text(HttpStatusCode.OK, Acknowledged);
    }

    /// <summary>
    /// Asks the host to read the payment of a newly recorded order now, instead of at its next poll. The delivery is a
    /// hint and never proof: nothing is marked paid here, the host calls the plugin's status read and records what it
    /// answers. A payment whose checkout is no longer remembered is left to the host's polling.
    /// </summary>
    /// <param name="payments">The host's payment API of the call.</param>
    /// <param name="orderNumber">The host's order number, already checked.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the host has taken the request, or when there was nothing to ask.</returns>
    private async Task RequestReadAsync(IPluginHostPaymentApi payments, string orderNumber, CancellationToken ct)
    {
        if (await _orders.FindCheckoutAsync(orderNumber, ct) is not { } checkoutId)
        {
            _logger.LogInformation(
                "A Lemon Squeezy order was recorded for a payment whose checkout is no longer remembered, so the host "
                + "is not asked to read it and its polling settles it");
            return;
        }

        await payments.RequestOrderReadAsync(checkoutId, ct);
    }

    /// <summary>Builds a plain text answer.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The text.</param>
    /// <returns>The raw reply.</returns>
    private static PluginReply Text(HttpStatusCode status, string body)
    {
        return PluginReply.Raw((int)status, Encoding.UTF8.GetBytes(body), TextPlain);
    }

    /// <summary>Reads a header that must be present exactly once.</summary>
    /// <param name="call">The call.</param>
    /// <param name="name">The header name, compared without regard to case.</param>
    /// <returns>The value, or <see langword="null"/> when the header is missing or sent more than once.</returns>
    private static string? SingleHeader(PluginCall call, string name)
    {
        foreach (var (key, values) in call.Headers)
        {
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
            {
                return values.Count == 1 ? values[0] : null;
            }
        }

        return null;
    }

    /// <summary>Tells whether a delivery is an order of the configured store and mode.</summary>
    /// <param name="delivery">The delivery.</param>
    /// <param name="orderId">The id of the order the delivery carries.</param>
    /// <param name="environment">The store, mode and currency of the configured mode.</param>
    /// <returns>
    /// <see langword="true"/> when the delivery carries an order resource with a valid id, of the configured
    /// store, and the flag of the configured mode.
    /// </returns>
    private static bool IsOrderOf(
        LemonSqueezyWebhookDelivery delivery, string orderId, LemonSqueezyEnvironment environment)
    {
        return delivery.DataType == OrdersType
            && LemonSqueezyIdentifiers.ReadNumber(orderId) is not null
            && delivery.StoreId == environment.StoreId
            && delivery.TestMode == LemonSqueezyModes.TestFlag(environment.Mode);
    }

    /// <summary>Records the order of a checkout, as the event and the status of the order say.</summary>
    /// <param name="name">The event.</param>
    /// <param name="status">The status of the order as the delivery reports it.</param>
    /// <param name="orderNumber">The host's order number, already checked.</param>
    /// <param name="orderId">The order id, already checked.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <see langword="true"/> when the delivery of a created order recorded an order that was not recorded before, so
    /// the host should read the payment; <see langword="false"/> for a replay, a refund notice and an order that was
    /// not worth a key.
    /// </returns>
    /// <exception cref="PluginStoreQuotaException">The plugin store is full.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="name"/>
    /// is not an event the plugin acts on.
    /// </exception>
    private async Task<bool> ApplyAsync(
        LemonSqueezyWebhookEvent name,
        LemonSqueezyOrderStatus status,
        string orderNumber,
        string orderId,
        CancellationToken ct)
    {
        if (status is LemonSqueezyOrderStatus.Failed or LemonSqueezyOrderStatus.Fraudulent)
        {
            // An order that failed is never paid or refunded from here; nothing is worth a key.
            return false;
        }

        switch (name)
        {
            case LemonSqueezyWebhookEvent.OrderCreated:
                var outcome = await _orders.RecordAsync(orderNumber, orderId, true, ct);
                if (outcome == LemonSqueezyRecordOutcome.Replaced)
                {
                    // A later order replaces an earlier one of the same checkout, which may be one that failed.
                    _logger.LogInformation(
                        "A Lemon Squeezy order {OrderId} replaced the order an earlier delivery recorded for the "
                        + "same checkout",
                        orderId);
                }

                return outcome is LemonSqueezyRecordOutcome.Recorded or LemonSqueezyRecordOutcome.Replaced;
            case LemonSqueezyWebhookEvent.OrderRefunded:
                // A refund notice only fills a gap; it never replaces the order a checkout already names, and a full
                // refund does not remove it, because the host may retry the last refund.
                await _orders.RecordAsync(orderNumber, orderId, false, ct);
                return false;
            case LemonSqueezyWebhookEvent.Unknown:
            default:
                throw new ArgumentOutOfRangeException(nameof(name), name, "Not an event the plugin acts on.");
        }
    }
}
