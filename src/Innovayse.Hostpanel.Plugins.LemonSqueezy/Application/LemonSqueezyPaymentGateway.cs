using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Lifecycle;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Http;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Webhooks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;

/// <summary>
/// Lemon Squeezy payment gateway plugin. A payment is a Lemon Squeezy checkout for the invoice amount, which the payer
/// completes on Lemon Squeezy's own hosted page; the checkout id is the gateway order id. The plugin also answers one
/// webhook route, but only to record which order belongs to which checkout, because the API finds no order by checkout.
/// Settlement is the host's polling of <see cref="GetStatusAsync(string, CancellationToken)"/>, which reads the order
/// from the API and reports it paid only when its amount, currency and mode check out. A paid order is refunded on
/// request. The checkout is prefilled with the payer's e-mail address, name and language when the host knows them, and
/// the admin's Test Connection button makes real authenticated reads (<see cref="IPluginStatus"/>). Configured from
/// the admin Integrations page through the <c>integration:lemonsqueezy:*</c> settings.
/// </summary>
public sealed class LemonSqueezyPaymentGateway : PaymentGatewayBase, IPaymentPlugin, IPluginEndpoints, IPluginStatus
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "lemonsqueezy";

    /// <summary>
    /// How long a checkout stays open after it is created. It is the plugin's own choice: long enough for a payer to
    /// come back to an invoice the same day, short enough that an abandoned checkout does not stay payable for ever.
    /// </summary>
    public static readonly TimeSpan CheckoutLifetime = TimeSpan.FromHours(24);

    /// <summary>
    /// The least time an earlier checkout must have left to be handed out again for a retry of the same payment; a
    /// checkout closer to its expiry is replaced, so the payer is never sent to a page about to close.
    /// </summary>
    public static readonly TimeSpan ReuseMargin = TimeSpan.FromHours(1);

    /// <summary>HTTP client used for every call to Lemon Squeezy.</summary>
    private readonly HttpClient _http;

    /// <summary>The clock the checkout expiry runs on.</summary>
    private readonly TimeProvider _time;

    /// <summary>Sends the calls to Lemon Squeezy with a deadline and reads their answers with a limit.</summary>
    private readonly PluginHttp _pluginHttp;

    /// <summary>The saved settings of the plugin.</summary>
    private readonly LemonSqueezySettings _settings;

    /// <summary>The orders the webhook recorded in the plugin's own store.</summary>
    private readonly LemonSqueezyOrderStore _orders;

    /// <summary>Initializes the gateway; called by the plugin activator.</summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClientFactory">Factory for the outbound HTTP client.</param>
    /// <param name="store">The plugin's own store, which the host provides to a plugin that asks for it.</param>
    public LemonSqueezyPaymentGateway(
        IConfiguration configuration,
        ILogger<LemonSqueezyPaymentGateway> logger,
        IHttpClientFactory httpClientFactory,
        IPluginStore store)
        : this(configuration, logger, httpClientFactory, store, TimeProvider.System)
    {
    }

    /// <summary>
    /// Initializes the gateway with the clock its timeouts and expiries run on; tests drive that clock.
    /// </summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClientFactory">Factory for the outbound HTTP client.</param>
    /// <param name="store">The plugin's own store.</param>
    /// <param name="time">The clock the request timeouts and the checkout expiry run on.</param>
    internal LemonSqueezyPaymentGateway(
        IConfiguration configuration,
        ILogger<LemonSqueezyPaymentGateway> logger,
        IHttpClientFactory httpClientFactory,
        IPluginStore store,
        TimeProvider time)
        : base(PluginId, configuration, logger)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(time);

        _http = httpClientFactory.CreateClient(PluginId);
        _time = time;
        _pluginHttp = new PluginHttp(time);
        _settings = new LemonSqueezySettings(GetConfig);
        _orders = new LemonSqueezyOrderStore(store);
    }

    /// <inheritdoc/>
    /// <exception cref="LemonSqueezyRejectedException">The currency setting is unusable.</exception>
    public string CurrencyCode => _settings.Currency().Numeric;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// The return URL is not an absolute https address, or the order number cannot travel in the custom data.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The amount is zero, negative or too large.</exception>
    /// <exception cref="LemonSqueezyRejectedException">
    /// A setting is missing or unusable (the webhook signing secret included), or Lemon Squeezy created a checkout
    /// that cannot be handed to the payer: one
    /// without a usable id, of another store or mode, for another amount or order, or on a page that is not Lemon
    /// Squeezy's.
    /// </exception>
    /// <exception cref="Exception">
    /// A failure of the Lemon Squeezy call: it refused it, answered unreadably or from another address, or could not be
    /// reached in time.
    /// </exception>
    public async Task<PaymentSession> CreatePaymentAsync(PaymentInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);

        // https only: the payer is sent back to this address, so it must not travel in clear.
        if (!Uri.TryCreate(instruction.ReturnUrl, UriKind.Absolute, out var returnUri)
            || returnUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("The return URL must be an absolute https address.", nameof(instruction));
        }

        if (!LemonSqueezyOrderLink.IsOrderNumber(instruction.OrderNumber))
        {
            throw new ArgumentException("The order number cannot be carried in the custom data.", nameof(instruction));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(instruction.AmountMinor);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(instruction.AmountMinor, LemonSqueezyAmounts.MaxMinor);

        // Without the signing secret no delivery can be verified, so no order would ever be recorded and the payment
        // could not be reconciled.
        _settings.RequireWebhookSecret();
        var environment = _settings.ConfiguredEnvironment();
        RequireConfiguredCurrency(instruction.Currency, environment);
        var order = new LemonSqueezyCheckoutOrder(
            instruction.OrderNumber,
            instruction.AmountMinor,
            instruction.ReturnUrl,
            LemonSqueezyProductNames.For(instruction.Description, instruction.OrderNumber),
            environment.StoreId,
            _settings.VariantId(environment.Mode),
            LemonSqueezyModes.TestFlag(environment.Mode),
            _time.GetUtcNow() + CheckoutLifetime,
            LemonSqueezyPayerEmails.Prefill(instruction.PayerEmail),
            LemonSqueezyLocales.For(instruction.Language),
            LemonSqueezyPayerNames.Prefill(instruction.PayerName),
            LemonSqueezyBillingCountries.Prefill(instruction.BillingCountry));
        var api = CreateClient(environment.Mode);

        // A retry of the same payment must not open a second checkout: the open one is handed out again.
        if (await FindOpenCheckoutAsync(api, order, ct) is { } open)
        {
            return open;
        }

        var checkout = await api.CreateCheckoutAsync(order, ct);

        if (!IsCheckoutOf(checkout, order) || checkout.Id is not { } id)
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.CheckoutNotUsable);
        }

        // The payer is sent to whatever address Lemon Squeezy names, so only a checkout page of a store passes.
        if (!LemonSqueezyHosts.IsCheckoutUrl(checkout.Url))
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.ForeignCheckoutPage);
        }

        await RememberCheckoutAsync(order.OrderNumber, id, ct);
        return new PaymentSession(id, checkout.Url);
    }

    /// <inheritdoc/>
    /// <exception cref="LemonSqueezyRejectedException">A setting is missing or unusable.</exception>
    /// <exception cref="Exception">
    /// A failure of a Lemon Squeezy call: a refusal for a reason other than a missing checkout, a rate limit, a server
    /// fault, or Lemon Squeezy could not be reached in time. It is never read as a state, so the host asks again.
    /// </exception>
    public async Task<GatewayPaymentStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);

        // An id that is not a checkout id is not one this plugin handed out, so Lemon Squeezy is not asked about it.
        if (!LemonSqueezyIdentifiers.IsCheckoutId(gatewayOrderId))
        {
            return Unknown();
        }

        var environment = _settings.ConfiguredEnvironment();
        var api = CreateClient(environment.Mode);
        var reader = new LemonSqueezyStatusReader(
            api, Locator(api, environment), _orders, environment, Logger, _time);
        if (await reader.ReadAsync(gatewayOrderId, ct) is { } status)
        {
            return status;
        }

        // Lemon Squeezy says it does not know the checkout under the key of the mode: the SDK reads a session the
        // gateway does not know as declined. The other mode's key is never tried, so a test key never touches live
        // and the reverse.
        return Unknown();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Lemon Squeezy takes no idempotency key, so the order is read first. The total refunded on it is compared with
    /// <see cref="RefundInstruction.AlreadyRefundedMinor"/> plus this amount: when it already reaches that, the refund
    /// is a retry and nothing is sent. Otherwise the amount is sent once. The answer is the order, so the reference is
    /// made from the order id and that total, which a retry repeats. The refund id and the amount are written to the
    /// order's record before the request, so a retry that finds the order still showing the old total sends nothing
    /// and is raised as unclear. A refund made in the Lemon Squeezy dashboard raises the refunded total too, so it can
    /// make a host refund look like a retry; that refund is then not sent, a warning is logged, and the reference
    /// answered is not proof that this plugin refunded anything.
    /// </remarks>
    /// <exception cref="ArgumentException">The gateway order id is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The amount is zero, negative or too large, or the amount already refunded is negative or too large.
    /// </exception>
    /// <exception cref="LemonSqueezyRejectedException">
    /// A setting is missing or unusable, the checkout or the order is unknown, not recorded by the webhook, not of the
    /// store and mode, not paid, in another currency, without readable amounts, would be refunded for more than it was
    /// paid, Lemon Squeezy did not confirm the refund, or the refund was started earlier and its outcome is unclear.
    /// Nothing is sent in the cases before the call.
    /// </exception>
    /// <exception cref="Exception">
    /// A failure of a Lemon Squeezy call. A refund request that timed out may still have been made, so it is raised,
    /// and the host's retry finds it through the refunded total.
    /// </exception>
    public async Task<string> RefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        ArgumentException.ThrowIfNullOrWhiteSpace(instruction.GatewayOrderId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(instruction.AmountMinor);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(instruction.AmountMinor, LemonSqueezyAmounts.MaxMinor);
        ArgumentOutOfRangeException.ThrowIfNegative(instruction.AlreadyRefundedMinor);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(instruction.AlreadyRefundedMinor, LemonSqueezyAmounts.MaxMinor);

        if (!LemonSqueezyIdentifiers.IsCheckoutId(instruction.GatewayOrderId))
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.CheckoutUnknown);
        }

        var environment = _settings.ConfiguredEnvironment();
        RequireConfiguredCurrency(instruction.Currency, environment);
        var api = CreateClient(environment.Mode);
        var refunds = new LemonSqueezyRefunds(api, Locator(api, environment), _orders, environment, Logger);
        return await refunds.RefundAsync(instruction, ct);
    }

    /// <inheritdoc/>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);

        // The settings are read per call, since the administrator may change them while the plugin is loaded.
        var endpoint = new LemonSqueezyWebhookEndpoint(
            _settings.TryEnvironment(), _settings.WebhookSecret(), new LemonSqueezyWebhookReader(), _orders, Logger);
        return await endpoint.HandleAsync(call, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The check behind the admin's Test Connection button (<see cref="LemonSqueezyConnectionCheck"/>). A missing or
    /// unusable setting is reported as unavailable and makes no call.
    /// </remarks>
    public async Task<PluginStatusReport> GetStatusAsync(CancellationToken ct)
    {
        LemonSqueezyConnectionCheck check;
        try
        {
            _settings.RequireWebhookSecret();
            var environment = _settings.ConfiguredEnvironment();
            check = new LemonSqueezyConnectionCheck(
                CreateClient(environment.Mode), environment, _settings.VariantId(environment.Mode), _orders);
        }
        catch (LemonSqueezyRejectedException ex)
        {
            // The message names the setting and never its value.
            return new PluginStatusReport(PluginHealth.Unavailable, ex.Message);
        }

        return await check.CheckAsync(ct);
    }

    /// <summary>
    /// Remembers which checkout the payment was created with, so the webhook of its order can ask the host to read the
    /// payment now. It is a hint and nothing depends on it: when the store is full the payment is still handed to the
    /// payer, a warning is logged, and the host's polling settles it.
    /// </summary>
    /// <param name="orderNumber">The host's order number.</param>
    /// <param name="checkoutId">The id of the checkout that was created.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the hint is written or the store refused it.</returns>
    private async Task RememberCheckoutAsync(string orderNumber, string checkoutId, CancellationToken ct)
    {
        try
        {
            await _orders.RememberCheckoutAsync(orderNumber, checkoutId, ct);
        }
        catch (PluginStoreQuotaException)
        {
            Logger.LogWarning(
                "The plugin store is full, so the checkout of a new payment could not be remembered; the payment is "
                + "settled by the host's polling instead of by the webhook");
        }
    }

    /// <summary>
    /// Finds the checkout an earlier attempt of the same payment created, when it can still be paid.
    /// </summary>
    /// <remarks>
    /// Lemon Squeezy takes no idempotency key, so the checkout remembered for the order number is read back. It is
    /// reused only when it is the checkout that would be created now (same store, variant, mode, price and order
    /// number, on a store page), has at least <see cref="ReuseMargin"/> left to live, and no order was recorded for
    /// it. Anything else, including a checkout Lemon Squeezy no longer knows, is replaced by a new one.
    /// </remarks>
    /// <param name="api">The client to ask with.</param>
    /// <param name="order">What the checkout would be created from.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The session of the open checkout, or <see langword="null"/> when a new one must be created.</returns>
    private async Task<PaymentSession?> FindOpenCheckoutAsync(
        ILemonSqueezyApi api, LemonSqueezyCheckoutOrder order, CancellationToken ct)
    {
        if (await _orders.FindCheckoutAsync(order.OrderNumber, ct) is not { } checkoutId
            || await _orders.FindAsync(order.OrderNumber, ct) is not null
            || await api.GetCheckoutAsync(checkoutId, ct) is not { } existing)
        {
            return null;
        }

        if (existing.Url is not { } url
            || !existing.IsFor(checkoutId)
            || !IsCheckoutOf(existing, order)
            || !LemonSqueezyHosts.IsCheckoutUrl(url)
            || existing.ExpiresAt is { } expiresAt && expiresAt - _time.GetUtcNow() < ReuseMargin)
        {
            return null;
        }

        return new PaymentSession(checkoutId, url);
    }

    /// <summary>
    /// Refuses an instruction the host states in another currency than the store charges in, so a payment or a refund
    /// is never made in the wrong currency. A host that states none (an older one) charges in the configured currency.
    /// </summary>
    /// <param name="currency">The ISO 4217 numeric code the host sent, or <see langword="null"/> when none.</param>
    /// <param name="environment">The store, mode and currency of the settings.</param>
    /// <exception cref="LemonSqueezyRejectedException">The host's currency is not the configured one.</exception>
    private static void RequireConfiguredCurrency(string? currency, LemonSqueezyEnvironment environment)
    {
        if (currency is not null && !string.Equals(currency, environment.Currency.Numeric, StringComparison.Ordinal))
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.UnsupportedCurrency);
        }
    }

    /// <summary>Tells whether a checkout is the one that was asked for.</summary>
    /// <param name="checkout">The checkout as Lemon Squeezy reported it.</param>
    /// <param name="order">What the checkout is created from.</param>
    /// <returns><see langword="true"/> when it has a checkout id and every checked member matches.</returns>
    private static bool IsCheckoutOf(LemonSqueezyCheckout checkout, LemonSqueezyCheckoutOrder order)
    {
        return LemonSqueezyIdentifiers.IsCheckoutId(checkout.Id)
            && checkout.StoreId == order.StoreId
            && checkout.VariantId == order.VariantId
            && checkout.TestMode == order.TestMode
            && checkout.CustomPriceMinor == order.AmountMinor
            && checkout.OrderNumber == order.OrderNumber;
    }

    /// <summary>Builds the status of a checkout Lemon Squeezy does not know.</summary>
    /// <returns>A declined state.</returns>
    private static GatewayPaymentStatus Unknown()
    {
        return new GatewayPaymentStatus(
            GatewayPaymentState.Declined, null, LemonSqueezyCheckoutState.NotFound.ToString());
    }

    /// <summary>Builds the locator of the order of a checkout.</summary>
    /// <param name="api">The client to ask with.</param>
    /// <param name="environment">The store, mode and currency every answer is checked against.</param>
    /// <returns>The locator.</returns>
    private LemonSqueezyOrderLocator Locator(ILemonSqueezyApi api, LemonSqueezyEnvironment environment)
    {
        return new LemonSqueezyOrderLocator(api, _orders, environment, Logger);
    }

    /// <summary>
    /// Gets the low-level client for one mode. It holds no state beyond the settings, so it is built per call and a
    /// changed setting takes effect at once. This is the only place a client is built.
    /// </summary>
    /// <param name="mode">The mode whose key authorises the calls.</param>
    /// <returns>A configured <see cref="ILemonSqueezyApi"/>.</returns>
    /// <exception cref="LemonSqueezyRejectedException">The key of the mode is missing or unusable.</exception>
    private LemonSqueezyApiClient CreateClient(LemonSqueezyMode mode)
    {
        return new LemonSqueezyApiClient(_http, _settings.ApiKey(mode), Logger, _pluginHttp);
    }
}
