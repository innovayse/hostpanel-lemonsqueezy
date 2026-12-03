using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Application;

/// <summary>
/// Creating a payment: the checkout that is asked for, what is done with the answer, and what is never handed to the
/// payer.
/// </summary>
public sealed class LemonSqueezyCreatePaymentTests
{
    /// <summary>The return address the sample instruction carries.</summary>
    private const string ReturnUrl = "https://panel.example.test/return";

    /// <summary>The path that creates a checkout.</summary>
    private const string CheckoutsPath = "/v1/checkouts";

    /// <summary>Builds the instruction of the sample payment, with any member replaced.</summary>
    /// <param name="orderNumber">The host order number.</param>
    /// <param name="amountMinor">The amount in cents.</param>
    /// <param name="returnUrl">The return address.</param>
    /// <param name="payerEmail">The payer's e-mail address the host knows, or <see langword="null"/> for none.</param>
    /// <param name="language">The language of the payment page the host asks for, or <see langword="null"/>.</param>
    /// <param name="description">The invoice text.</param>
    /// <param name="payerName">The payer's name the host knows, or <see langword="null"/> for none.</param>
    /// <returns>The instruction.</returns>
    internal static PaymentInstruction Instruction(
        string orderNumber = LemonSqueezySamples.OrderNumber,
        long amountMinor = LemonSqueezySamples.AmountMinor,
        string returnUrl = ReturnUrl,
        string? description = "Hosting, one month",
        string? payerEmail = null,
        string? language = "en",
        string? payerName = null)
    {
        return new PaymentInstruction(
            orderNumber, amountMinor, returnUrl, description, language, PayerEmail: payerEmail)
        {
            PayerName = payerName,
        };
    }

    /// <summary>Sets up the answer of the create call.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="body">The body to answer, or <see langword="null"/> for a good checkout.</param>
    /// <param name="status">The status to answer.</param>
    private static void Answer(
        GatewayHarness harness, string? body = null, HttpStatusCode status = HttpStatusCode.Created)
    {
        harness.Handler.Reply(HttpMethod.Post, CheckoutsPath, status, body ?? LemonSqueezySamples.Checkout());
    }

    /// <summary>Reads the JSON body of the one request the plugin sent.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The parsed body; the caller disposes it.</returns>
    private static JsonDocument SentBody(GatewayHarness harness)
    {
        return JsonDocument.Parse(Assert.Single(harness.Handler.Requests).Body);
    }

    /// <summary>
    /// A payment is a checkout for the invoice amount on the configured variant, and the session carries the checkout
    /// id and the page of the store.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_AGoodInstruction_AnswersTheCheckoutIdAndItsPage()
    {
        using var harness = new GatewayHarness();
        Answer(harness);

        var session = await harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None);

        Assert.Equal(LemonSqueezySamples.CheckoutId, session.GatewayOrderId);
        Assert.Equal(LemonSqueezySamples.CheckoutUrl, session.RedirectUrl);
    }

    /// <summary>
    /// Without the webhook signing secret no order could ever be recorded, so no checkout is created: the payment is
    /// refused naming the setting, before any call.
    /// </summary>
    /// <param name="value">The saved secret, or <see langword="null"/> for none.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task CreatePaymentAsync_NoWebhookSecret_IsRefusedBeforeAnyCall(string? value)
    {
        using var harness = new GatewayHarness(
            new Dictionary<string, string?> { [LemonSqueezyConfigKeys.WebhookSecret] = value });

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None));

        Assert.Equal("SettingMissing", refusal.Rejection.ToString());
        Assert.Equal(LemonSqueezyConfigKeys.WebhookSecret, refusal.Setting);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>The request is authorised by the key alone, in the header, over https to the API host.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_TheRequest_CarriesTheKeyOnlyInTheAuthorizationHeader()
    {
        using var harness = new GatewayHarness();
        Answer(harness);

        await harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None);

        var request = Assert.Single(harness.Handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("api.lemonsqueezy.com", request.Host);
        Assert.Equal("Bearer " + GatewayHarness.TestApiKey, request.Headers["Authorization"]);
        Assert.Contains("application/vnd.api+json", request.Headers["Accept"], StringComparison.Ordinal);
        Assert.Equal("application/vnd.api+json", request.Headers["Content-Type"]);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, request.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(LemonSqueezySamples.WebhookSecret, request.Body, StringComparison.Ordinal);
    }

    /// <summary>
    /// The body is the documented JSON:API checkout: the custom price, the order number in the custom data, the return
    /// address, the one variant, the expiry a day ahead, the test flag, and the store and variant relationships.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_TheBody_IsTheDocumentedCheckout()
    {
        using var harness = new GatewayHarness();
        Answer(harness);

        await harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None);

        using var body = SentBody(harness);
        var data = body.RootElement.GetProperty("data");
        var attributes = data.GetProperty("attributes");
        var options = attributes.GetProperty("product_options");
        Assert.Equal("checkouts", data.GetProperty("type").GetString());
        Assert.Equal(2500, attributes.GetProperty("custom_price").GetInt64());
        Assert.True(attributes.GetProperty("test_mode").GetBoolean());
        Assert.Equal("2026-11-13T10:00:00Z", attributes.GetProperty("expires_at").GetString());
        Assert.Equal(ReturnUrl, options.GetProperty("redirect_url").GetString());
        Assert.Equal("Hosting, one month", options.GetProperty("name").GetString());
        Assert.Equal(88, Assert.Single(options.GetProperty("enabled_variants").EnumerateArray()).GetInt64());
        Assert.False(attributes.GetProperty("checkout_options").GetProperty("discount").GetBoolean());
        Assert.Equal(
            LemonSqueezySamples.OrderNumber,
            attributes.GetProperty("checkout_data").GetProperty("custom").GetProperty("hostpanel_order").GetString());
        var relationships = data.GetProperty("relationships");
        Assert.Equal("stores", relationships.GetProperty("store").GetProperty("data").GetProperty("type").GetString());
        Assert.Equal("77", relationships.GetProperty("store").GetProperty("data").GetProperty("id").GetString());
        Assert.Equal(
            "variants", relationships.GetProperty("variant").GetProperty("data").GetProperty("type").GetString());
        Assert.Equal("88", relationships.GetProperty("variant").GetProperty("data").GetProperty("id").GetString());
    }

    /// <summary>
    /// The expiry is a day after the moment the checkout is made, by the clock the gateway was given.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_TheExpiry_IsADayAfterNow()
    {
        using var harness = new GatewayHarness();
        harness.Time.Advance(TimeSpan.FromMinutes(125));
        Answer(harness);

        await harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None);

        using var body = SentBody(harness);
        var attributes = body.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal("2026-11-13T12:05:00Z", attributes.GetProperty("expires_at").GetString());
        Assert.Equal(TimeSpan.FromHours(24), LemonSqueezyPaymentGateway.CheckoutLifetime);
    }

    /// <summary>Live mode uses the live key, store and variant, and says the checkout is not a test.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_InLiveMode_UsesTheLiveKeyStoreAndVariant()
    {
        using var harness = new GatewayHarness(GatewayHarness.LiveWith((LemonSqueezyConfigKeys.Mode, "live")));
        Answer(harness, LemonSqueezySamples.Checkout(storeId: "177", variantId: "188", testMode: "false"));

        var session = await harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None);

        Assert.Equal(LemonSqueezySamples.CheckoutId, session.GatewayOrderId);
        var request = Assert.Single(harness.Handler.Requests);
        Assert.Equal("Bearer " + GatewayHarness.LiveApiKey, request.Headers["Authorization"]);
        using var body = SentBody(harness);
        var data = body.RootElement.GetProperty("data");
        Assert.False(data.GetProperty("attributes").GetProperty("test_mode").GetBoolean());
        Assert.Equal(
            "177",
            data.GetProperty("relationships").GetProperty("store").GetProperty("data").GetProperty("id").GetString());
        Assert.Equal(
            "188",
            data.GetProperty("relationships").GetProperty("variant").GetProperty("data").GetProperty("id").GetString());
    }

    /// <summary>
    /// The product name is the invoice text cut to 100 characters, or the order number when there is none.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_TheProductName_IsTheCutInvoiceTextOrTheOrderNumber()
    {
        using var harness = new GatewayHarness();

        // Two payments, so the second is not a retry that would reuse the checkout of the first.
        Answer(harness);
        Answer(harness, LemonSqueezySamples.Checkout(custom: "{\"hostpanel_order\":\"INV-1002\"}"));

        await harness.Gateway.CreatePaymentAsync(
            Instruction(description: new string('x', 400)), CancellationToken.None);
        await harness.Gateway.CreatePaymentAsync(
            Instruction(orderNumber: "INV-1002", description: null), CancellationToken.None);

        var names = harness.Handler.Requests
            .Select(r => JsonDocument.Parse(r.Body).RootElement.GetProperty("data").GetProperty("attributes")
                .GetProperty("product_options").GetProperty("name").GetString())
            .ToList();
        Assert.Equal(new string('x', 100), names[0]);
        Assert.Equal("INV-1002", names[1]);
    }

    /// <summary>A return address that is not an absolute https address is refused before any call.</summary>
    /// <param name="returnUrl">The return address.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("http://panel.example.test/return")]
    [InlineData("/return")]
    [InlineData("")]
    [InlineData("javascript:alert(1)")]
    public async Task CreatePaymentAsync_AReturnUrlThatIsNotHttps_IsRefusedBeforeAnyCall(string returnUrl)
    {
        using var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction(returnUrl: returnUrl), CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>An order number that cannot travel in the custom data is refused before any call.</summary>
    /// <param name="orderNumber">The order number.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData(" INV-1")]
    [InlineData("INV\n1")]
    public async Task CreatePaymentAsync_AnOrderNumberThatCannotBeCarried_IsRefusedBeforeAnyCall(string orderNumber)
    {
        using var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction(orderNumber: orderNumber), CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>An amount that is zero, negative or too large is refused before any call.</summary>
    /// <param name="amountMinor">The amount in cents.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(2147483648L)]
    public async Task CreatePaymentAsync_AnAmountOutOfRange_IsRefusedBeforeAnyCall(long amountMinor)
    {
        using var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction(amountMinor: amountMinor), CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A checkout page that is not one of a store of Lemon Squeezy is never handed to the payer, whatever else the
    /// answer says.
    /// </summary>
    /// <param name="url">The raw JSON fragment of the page address.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("\"https://evil.example/checkout\"")]
    [InlineData("\"http://synthetic-store.lemonsqueezy.com/checkout\"")]
    [InlineData("\"https://api.lemonsqueezy.com/v1/checkouts\"")]
    [InlineData("\"https://synthetic-store.lemonsqueezy.com.evil.example/checkout\"")]
    [InlineData("null")]
    public async Task CreatePaymentAsync_AForeignPage_IsRefused(string url)
    {
        using var harness = new GatewayHarness();
        Answer(harness, LemonSqueezySamples.Checkout(url: url));

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None));

        Assert.Equal("ForeignCheckoutPage", refusal.Rejection.ToString());
    }

    /// <summary>
    /// A checkout that is not what was asked for is refused: no usable id, another store, variant, mode, price or
    /// order.
    /// </summary>
    /// <param name="member">The member of the answer that is wrong.</param>
    /// <param name="fragment">The raw JSON fragment it carries.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("id", "null")]
    [InlineData("id", "\"not-a-uuid\"")]
    [InlineData("storeId", "99")]
    [InlineData("storeId", "null")]
    [InlineData("variantId", "89")]
    [InlineData("customPrice", "2499")]
    [InlineData("customPrice", "2500.5")]
    [InlineData("customPrice", "null")]
    [InlineData("testMode", "false")]
    [InlineData("testMode", "null")]
    [InlineData("custom", "{\"hostpanel_order\":\"INV-9999\"}")]
    [InlineData("custom", "[]")]
    public async Task CreatePaymentAsync_ACheckoutThatIsNotWhatWasAskedFor_IsRefused(string member, string fragment)
    {
        using var harness = new GatewayHarness();
        Answer(harness, member switch
        {
            "id" => LemonSqueezySamples.Checkout(id: fragment),
            "storeId" => LemonSqueezySamples.Checkout(storeId: fragment),
            "variantId" => LemonSqueezySamples.Checkout(variantId: fragment),
            "customPrice" => LemonSqueezySamples.Checkout(customPrice: fragment),
            "testMode" => LemonSqueezySamples.Checkout(testMode: fragment),
            "custom" => LemonSqueezySamples.Checkout(custom: fragment),
            _ => throw new ArgumentOutOfRangeException(nameof(member)),
        });

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None));

        Assert.Equal("CheckoutNotUsable", refusal.Rejection.ToString());
    }

    /// <summary>
    /// A refusal by Lemon Squeezy is raised with its status and the listed title and pointer only: its free text, the
    /// key and the secret never appear in the exception or in a log line.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ARefusal_IsRaisedWithoutFreeTextOrSecrets()
    {
        using var harness = new GatewayHarness();
        Answer(
            harness,
            LemonSqueezySamples.Error("Unprocessable Entity", "/data/attributes/custom_price"),
            HttpStatusCode.UnprocessableEntity);

        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None));

        Assert.Equal("Refused", failure.Kind.ToString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, failure.HttpStatus);
        Assert.Contains("Unprocessable Entity", failure.Message, StringComparison.Ordinal);
        Assert.Contains("/data/attributes/custom_price", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("FREE-TEXT-DETAIL", failure.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, failure.ToString(), StringComparison.Ordinal);
        var warning = Assert.Single(harness.Logger.Warnings);
        Assert.Contains("HTTP 422", warning, StringComparison.Ordinal);
        Assert.DoesNotContain("FREE-TEXT-DETAIL", warning, StringComparison.Ordinal);
        Assert.DoesNotContain(
            harness.Logger.Entries, e => e.Message.Contains(GatewayHarness.TestApiKey, StringComparison.Ordinal));
    }

    /// <summary>A rate limit and a server fault are raised as what they are, never turned into a payment.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="kind">The name of the failure kind.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "RateLimited")]
    [InlineData(HttpStatusCode.InternalServerError, "ServerError")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "ServerError")]
    public async Task CreatePaymentAsync_ARateLimitOrAServerFault_IsRaised(HttpStatusCode status, string kind)
    {
        using var harness = new GatewayHarness();
        Answer(harness, LemonSqueezySamples.Error("Too Many Requests"), status);

        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None));

        Assert.Equal(kind, failure.Kind.ToString());
    }

    /// <summary>No log line carries the key or the webhook secret when a payment is created.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_Logging_NeverCarriesTheKeyOrTheSecret()
    {
        using var harness = new GatewayHarness();
        Answer(harness);

        await harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None);

        Assert.DoesNotContain(
            harness.Logger.Entries,
            e => e.Message.Contains(GatewayHarness.TestApiKey, StringComparison.Ordinal)
                || e.Message.Contains(LemonSqueezySamples.WebhookSecret, StringComparison.Ordinal));
        Assert.DoesNotContain(harness.Logger.Entries, e => e.Level >= LogLevel.Warning);
    }

    /// <summary>
    /// The payer's e-mail address and a documented language prefill the checkout, and the address reaches no log line.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_AnEmailAndALanguage_PrefillTheCheckout()
    {
        using var harness = new GatewayHarness();
        Answer(harness);

        await harness.Gateway.CreatePaymentAsync(
            Instruction(payerEmail: " payer@example.test ", language: "ru"), CancellationToken.None);

        using var body = SentBody(harness);
        var attributes = body.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal("payer@example.test", attributes.GetProperty("checkout_data").GetProperty("email").GetString());
        Assert.Equal("ru", attributes.GetProperty("checkout_options").GetProperty("locale").GetString());
        Assert.DoesNotContain(
            harness.Logger.Entries, entry => entry.Message.Contains("payer@example.test", StringComparison.Ordinal));
    }

    /// <summary>
    /// Without an address, with one that cannot be an address, and with a language Lemon Squeezy does not document,
    /// nothing is prefilled and the payer types it on the page, as before.
    /// </summary>
    /// <param name="payerEmail">The address the host passed.</param>
    /// <param name="language">The language the host passed.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null, null)]
    [InlineData("not an address", "hy")]
    [InlineData("   ", "")]
    public async Task CreatePaymentAsync_NoUsableEmailOrLanguage_PrefillsNothing(string? payerEmail, string? language)
    {
        using var harness = new GatewayHarness();
        Answer(harness);

        await harness.Gateway.CreatePaymentAsync(
            Instruction(payerEmail: payerEmail, language: language), CancellationToken.None);

        using var body = SentBody(harness);
        var attributes = body.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.False(attributes.GetProperty("checkout_data").TryGetProperty("email", out _));
        Assert.False(attributes.GetProperty("checkout_options").TryGetProperty("locale", out _));
    }

    /// <summary>The payer's name prefills the checkout and reaches no log line; an unusable one is left out.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ANameAndAnUnusableName_PrefillOnlyTheUsableOne()
    {
        using var named = new GatewayHarness();
        Answer(named);
        using var unnamed = new GatewayHarness();
        Answer(unnamed);

        await named.Gateway.CreatePaymentAsync(Instruction(payerName: " Anna Petrosyan "), CancellationToken.None);
        await unnamed.Gateway.CreatePaymentAsync(Instruction(payerName: "Anna\nPetrosyan"), CancellationToken.None);

        using var body = SentBody(named);
        var data = body.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("checkout_data");
        Assert.Equal("Anna Petrosyan", data.GetProperty("name").GetString());
        Assert.DoesNotContain(
            named.Logger.Entries, entry => entry.Message.Contains("Anna", StringComparison.Ordinal));
        using var other = SentBody(unnamed);
        var otherData = other.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("checkout_data");
        Assert.False(otherData.TryGetProperty("name", out _));
    }

    /// <summary>
    /// The checkout of a created payment is remembered under the order number for two days, so the webhook can ask
    /// the host to read the payment.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_AGoodCheckout_IsRememberedForTwoDays()
    {
        using var harness = new GatewayHarness();
        Answer(harness);
        var key = LemonSqueezyOrderLink.CheckoutKey(LemonSqueezySamples.OrderNumber);

        await harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None);

        Assert.Equal(LemonSqueezySamples.CheckoutId, harness.Store.Values[key]);
        Assert.Equal(TimeSpan.FromDays(2), harness.Store.Lifetimes[key]);
        Assert.Single(harness.Store.Values);
    }

    /// <summary>A checkout that is not usable is never remembered.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ACheckoutThatIsNotUsable_IsNotRemembered()
    {
        using var harness = new GatewayHarness();
        Answer(harness, LemonSqueezySamples.Checkout(storeId: "99"));

        await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None));

        Assert.Empty(harness.Store.Values);
    }

    /// <summary>
    /// A full store never refuses a payment: the hint is optional, so the payer is still sent to the checkout and a
    /// warning is logged.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_AFullStore_StillHandsOverTheCheckout()
    {
        using var harness = new GatewayHarness();
        Answer(harness);
        harness.Store.FailWrites = true;

        var session = await harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None);

        Assert.Equal(LemonSqueezySamples.CheckoutId, session.GatewayOrderId);
        Assert.Empty(harness.Store.Values);
        Assert.Contains("store is full", Assert.Single(harness.Logger.Warnings), StringComparison.Ordinal);
    }

    /// <summary>
    /// A retry of the same payment, while its checkout is open and unpaid, is answered with that checkout: the
    /// checkout is read back and no second one is created.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ARetryWhileTheCheckoutIsOpen_ReusesItAndCreatesNoSecond()
    {
        using var harness = new GatewayHarness();
        Answer(harness);
        harness.Handler.Reply(HttpMethod.Get, GatewayHarness.CheckoutPath, HttpStatusCode.OK, LemonSqueezySamples.Checkout());

        var first = await harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None);
        var retry = await harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None);

        Assert.Equal(first, retry);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, CheckoutsPath));
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Get, GatewayHarness.CheckoutPath));
    }

    /// <summary>
    /// A retry whose checkout is gone, close to its expiry, for another amount or already has an order gets a new
    /// checkout instead.
    /// </summary>
    /// <param name="case">Which reason the earlier checkout cannot be reused.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("unknown")]
    [InlineData("expiring")]
    [InlineData("otherAmount")]
    [InlineData("ordered")]
    public async Task CreatePaymentAsync_ARetryWhoseCheckoutCannotBeReused_CreatesANewOne(string @case)
    {
        using var harness = new GatewayHarness();
        Answer(harness);
        await harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None);
        switch (@case)
        {
            case "unknown":
                harness.Handler.Reply(
                    HttpMethod.Get, GatewayHarness.CheckoutPath, HttpStatusCode.NotFound, "{\"errors\":[{\"status\":\"404\"}]}");
                break;
            case "expiring":
                harness.Time.Advance(TimeSpan.FromMinutes(23 * 60 + 30));
                harness.Handler.Reply(
                    HttpMethod.Get, GatewayHarness.CheckoutPath, HttpStatusCode.OK, LemonSqueezySamples.Checkout());
                break;
            case "otherAmount":
                harness.Handler.Reply(
                    HttpMethod.Get,
                    GatewayHarness.CheckoutPath,
                    HttpStatusCode.OK,
                    LemonSqueezySamples.Checkout(customPrice: "9900"));
                break;
            default:
                await new LemonSqueezyOrderStore(harness.Store).RecordAsync(
                    LemonSqueezySamples.OrderNumber, LemonSqueezySamples.OrderId, false, CancellationToken.None);
                break;
        }

        Answer(harness);
        await harness.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None);

        Assert.Equal(2, harness.Handler.Count(HttpMethod.Post, CheckoutsPath));
    }

    /// <summary>The payer's billing country prefills the checkout in upper case; an unusable one is left out.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ACountryAndAnUnusableCountry_PrefillOnlyTheUsableOne()
    {
        using var usable = new GatewayHarness();
        Answer(usable);
        using var unusable = new GatewayHarness();
        Answer(unusable);

        await usable.Gateway.CreatePaymentAsync(Instruction() with { BillingCountry = "am" }, CancellationToken.None);
        await unusable.Gateway.CreatePaymentAsync(
            Instruction() with { BillingCountry = "Armenia" }, CancellationToken.None);

        using var body = SentBody(usable);
        var data = body.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("checkout_data");
        Assert.Equal("AM", data.GetProperty("billing_address").GetProperty("country").GetString());
        using var other = SentBody(unusable);
        var otherData = other.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("checkout_data");
        Assert.False(otherData.TryGetProperty("billing_address", out _));
    }

    /// <summary>
    /// An invoice the host states in another currency than the store charges in is refused before any call, and one
    /// in the configured currency, or none at all (an older host), is charged.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_AnotherCurrencyThanTheStore_IsRefusedBeforeAnyCall()
    {
        using var wrong = new GatewayHarness();
        using var same = new GatewayHarness();
        Answer(same);
        using var unstated = new GatewayHarness();
        Answer(unstated);

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => wrong.Gateway.CreatePaymentAsync(Instruction() with { Currency = "978" }, CancellationToken.None));
        await same.Gateway.CreatePaymentAsync(Instruction() with { Currency = "840" }, CancellationToken.None);
        await unstated.Gateway.CreatePaymentAsync(Instruction(), CancellationToken.None);

        Assert.Equal("UnsupportedCurrency", refusal.Rejection.ToString());
        Assert.Empty(wrong.Handler.Requests);
        Assert.Single(same.Handler.Requests);
    }
}
