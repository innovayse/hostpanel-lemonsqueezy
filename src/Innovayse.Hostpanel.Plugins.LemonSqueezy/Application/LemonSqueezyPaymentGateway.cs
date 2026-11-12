using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;

/// <summary>
/// Lemon Squeezy payment gateway plugin. A payment is a Lemon Squeezy checkout for the invoice amount, which the payer
/// completes on Lemon Squeezy's own hosted page; the checkout id is the gateway order id. The plugin also answers one
/// webhook route, but only to record which order belongs to which checkout, because the API finds no order by checkout.
/// Settlement is the host's polling of <see cref="GetStatusAsync"/>, which reads the order from the API and reports it
/// paid only when its total, currency and mode check out. A paid order is refunded on request. Configured from the
/// admin Integrations page through the <c>integration:lemonsqueezy:*</c> settings.
/// </summary>
public sealed class LemonSqueezyPaymentGateway : PaymentGatewayBase, IPaymentPlugin, IPluginEndpoints
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "lemonsqueezy";

    /// <summary>
    /// How long a checkout stays open after it is created. It is the plugin's own choice: long enough for a payer to
    /// come back to an invoice the same day, short enough that an abandoned checkout does not stay payable for ever.
    /// </summary>
    public static readonly TimeSpan CheckoutLifetime = TimeSpan.FromHours(24);

    /// <summary>HTTP client used for every call to Lemon Squeezy.</summary>
    private readonly HttpClient _http;

    /// <summary>The clock the request timeouts and the checkout expiry run on.</summary>
    private readonly TimeProvider _time;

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
    /// A setting is missing or unusable, or Lemon Squeezy created a checkout that cannot be handed to the payer: one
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

        var environment = _settings.ConfiguredEnvironment();
        var order = new LemonSqueezyCheckoutOrder(
            instruction.OrderNumber,
            instruction.AmountMinor,
            instruction.ReturnUrl,
            LemonSqueezyProductNames.For(instruction.Description, instruction.OrderNumber),
            environment.StoreId,
            _settings.VariantId(environment.Mode),
            LemonSqueezyModes.TestFlag(environment.Mode),
            _time.GetUtcNow() + CheckoutLifetime);
        var checkout = await CreateClient(environment.Mode).CreateCheckoutAsync(order, ct);

        if (checkout.Id is not { } id
            || !LemonSqueezyIdentifiers.IsCheckoutId(id)
            || checkout.StoreId != order.StoreId
            || checkout.VariantId != order.VariantId
            || checkout.TestMode != order.TestMode
            || checkout.CustomPriceMinor != order.AmountMinor
            || checkout.OrderNumber != order.OrderNumber)
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.CheckoutNotUsable);
        }

        // The payer is sent to whatever address Lemon Squeezy names, so only a checkout page of a store passes.
        if (!LemonSqueezyHosts.IsCheckoutUrl(checkout.Url))
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.ForeignCheckoutPage);
        }

        return new PaymentSession(id, checkout.Url);
    }

    /// <inheritdoc/>
    /// <exception cref="LemonSqueezyRejectedException">
    /// A setting is missing or unusable, or Lemon Squeezy does not know the checkout under the key of the mode but does
    /// under the other mode's key.
    /// </exception>
    /// <exception cref="Exception">
    /// A failure of a Lemon Squeezy call, or of the look under the other mode's key: a refusal for a reason other than
    /// a missing checkout, a rate limit, a server fault, or Lemon Squeezy could not be reached in time. It is never
    /// read as a state, so the host asks again.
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

        await ThrowWhenInTheOtherModeAsync(gatewayOrderId, environment.Mode, ct);

        // Lemon Squeezy says it does not know the checkout: like a payment that never completed.
        return Unknown();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Not supported: this overload carries no total the order has already refunded, so a repeat could not be told from
    /// a new refund. The host calls <see cref="RefundAsync(RefundInstruction, CancellationToken)"/> instead.
    /// </remarks>
    /// <exception cref="NotSupportedException">Always: a refund needs the amount already refunded.</exception>
    public Task<string> RefundAsync(string gatewayOrderId, long amountMinor, CancellationToken ct)
    {
        throw new NotSupportedException(
            "Lemon Squeezy refunds need the amount already refunded; use the overload that takes a RefundInstruction.");
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Lemon Squeezy takes no idempotency key, so the order is read first. The total refunded on it is compared with
    /// <see cref="RefundInstruction.AlreadyRefundedMinor"/> plus this amount: when it already reaches that, the refund
    /// is a retry and nothing is sent. Otherwise the amount is sent once. The answer is the order, so the reference is
    /// made from the order id and that total, which a retry repeats. A refund made in the Lemon Squeezy dashboard
    /// raises the refunded total too, so it can make a host refund look like a retry; that refund is then not sent.
    /// </remarks>
    /// <exception cref="ArgumentException">The gateway order id is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The amount is zero, negative or too large, or the amount already refunded is negative or too large.
    /// </exception>
    /// <exception cref="LemonSqueezyRejectedException">
    /// A setting is missing or unusable, the checkout or the order is unknown, not recorded by the webhook, not of the
    /// store and mode, not paid, in another currency, without readable amounts, would be refunded for more than it was
    /// paid, or Lemon Squeezy did not confirm the refund. Nothing is sent in the cases before the call.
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
        var api = CreateClient(environment.Mode);
        var refunds = new LemonSqueezyRefunds(api, Locator(api, environment), environment, Logger);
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
    /// Called when Lemon Squeezy does not know a checkout under the key of the current mode. If the other mode is set
    /// up and Lemon Squeezy knows the checkout there, the payment was made in the other mode, which is a setup mistake
    /// the administrator must see, not a payment that never completed. If the other mode is not set up there is nothing
    /// to look in, so the missing checkout stays missing. Only a missing checkout under the other key counts as "not
    /// there"; any other answer is raised, since the question was not answered.
    /// </summary>
    /// <param name="checkoutId">The checkout id.</param>
    /// <param name="mode">The mode the plugin is set to.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the check is done.</returns>
    /// <exception cref="LemonSqueezyRejectedException">The checkout exists in the other mode.</exception>
    /// <exception cref="Exception">
    /// A failure of the look in the other mode for a reason other than a missing checkout.
    /// </exception>
    private async Task ThrowWhenInTheOtherModeAsync(string checkoutId, LemonSqueezyMode mode, CancellationToken ct)
    {
        var other = LemonSqueezyModes.Other(mode);
        if (!_settings.CanBuildClient(other))
        {
            return;
        }

        if (await CreateClient(other).GetCheckoutAsync(checkoutId, ct) is not null)
        {
            throw new LemonSqueezyRejectedException(LemonSqueezyRejection.OtherModeHasPayment);
        }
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
        return new LemonSqueezyApiClient(_http, _settings.ApiKey(mode), Logger, _time);
    }
}
