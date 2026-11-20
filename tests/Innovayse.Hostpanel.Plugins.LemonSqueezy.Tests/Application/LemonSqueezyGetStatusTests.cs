using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Application;

/// <summary>
/// Reading the state of a payment: Paid only for an order the API reports paid with the right total, currency and
/// mode, never from the webhook, and every doubt is pending with a warning.
/// </summary>
public sealed class LemonSqueezyGetStatusTests
{
    /// <summary>The store key the webhook records the sample order under.</summary>
    private static readonly string OrderKey = LemonSqueezyOrderLink.StoreKey(LemonSqueezySamples.OrderNumber);

    /// <summary>Sets up a harness whose Lemon Squeezy answers a checkout and an order.</summary>
    /// <param name="order">The order to answer, or <see langword="null"/> for a good paid one.</param>
    /// <param name="checkout">The checkout to answer, or <see langword="null"/> for a good one.</param>
    /// <param name="recorded">Whether the webhook recorded the order of the checkout.</param>
    /// <param name="overrides">Settings to replace.</param>
    /// <param name="orderStatus">The HTTP status the order read answers with.</param>
    /// <returns>The harness.</returns>
    private static async Task<GatewayHarness> PreparedAsync(
        string? order = null,
        string? checkout = null,
        bool recorded = true,
        IReadOnlyDictionary<string, string?>? overrides = null,
        HttpStatusCode orderStatus = HttpStatusCode.OK)
    {
        var harness = new GatewayHarness(overrides);
        harness.Handler.Reply(
            HttpMethod.Get, GatewayHarness.CheckoutPath, HttpStatusCode.OK, checkout ?? LemonSqueezySamples.Checkout());
        harness.Handler.Reply(
            HttpMethod.Get, GatewayHarness.OrderPath, orderStatus, order ?? LemonSqueezySamples.Order());
        if (recorded)
        {
            await harness.Store.SetAsync(OrderKey, LemonSqueezySamples.OrderId, CancellationToken.None);
        }

        return harness;
    }

    /// <summary>Asks the gateway for the state of the sample checkout.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The state.</returns>
    private static Task<GatewayPaymentStatus> StatusAsync(GatewayHarness harness)
    {
        return harness.Gateway.GetStatusAsync(LemonSqueezySamples.CheckoutId, CancellationToken.None);
    }

    /// <summary>
    /// An order the API reports paid, with the total of the checkout in the configured currency and mode, is paid, and
    /// the answer carries the order id, the amount and the numeric currency the host compares with the invoice.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_APaidOrderThatChecksOut_IsPaid()
    {
        using var harness = await PreparedAsync();

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(LemonSqueezySamples.OrderId, status.TransactionId);
        Assert.Equal("Paid", status.RawStatus);
        Assert.Equal(2500, status.AmountMinor);
        Assert.Equal("840", status.Currency);
        Assert.Empty(harness.Logger.Warnings);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Get, GatewayHarness.OrderPath));
    }

    /// <summary>
    /// The state is read from the API every time: a webhook that says paid changes nothing until the API says it, and
    /// the order is fetched for every read.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_EveryRead_AsksTheApiForTheOrder()
    {
        using var harness = await PreparedAsync(order: LemonSqueezySamples.Order(status: "\"pending\""));

        var first = await StatusAsync(harness);
        var second = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, first.State);
        Assert.Equal(GatewayPaymentState.Pending, second.State);
        Assert.Equal(2, harness.Handler.Count(HttpMethod.Get, GatewayHarness.OrderPath));
    }

    /// <summary>The requests carry the key only in the Authorization header and go to the API host.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_TheRequests_CarryTheKeyOnlyInTheAuthorizationHeader()
    {
        using var harness = await PreparedAsync();

        await StatusAsync(harness);

        Assert.Equal(2, harness.Handler.Requests.Count);
        Assert.All(harness.Handler.Requests, request =>
        {
            Assert.Equal("api.lemonsqueezy.com", request.Host);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("Bearer " + GatewayHarness.TestApiKey, request.Headers["Authorization"]);
            Assert.DoesNotContain(GatewayHarness.TestApiKey, request.Path, StringComparison.Ordinal);
            Assert.Equal(string.Empty, request.Body);
        });
    }

    /// <summary>A checkout whose order the webhook has not recorded yet is pending while it is open.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_NoOrderRecordedWhileTheCheckoutIsOpen_IsPending()
    {
        using var harness = await PreparedAsync(recorded: false);

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Equal("AwaitingOrder", status.RawStatus);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, GatewayHarness.OrderPath));
    }

    /// <summary>
    /// Without an order the payment stays pending until the checkout has expired and the grace for a late webhook has
    /// passed, and only then is it declined.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_NoOrderAfterTheExpiryAndTheGrace_IsDeclined()
    {
        using var harness = await PreparedAsync(recorded: false);

        harness.Time.Advance(TimeSpan.FromHours(24));
        var atExpiry = await StatusAsync(harness);
        harness.Time.Advance(TimeSpan.FromMinutes(59));
        var insideTheGrace = await StatusAsync(harness);
        harness.Time.Advance(TimeSpan.FromMinutes(1));
        var afterTheGrace = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, atExpiry.State);
        Assert.Equal(GatewayPaymentState.Pending, insideTheGrace.State);
        Assert.Equal(GatewayPaymentState.Declined, afterTheGrace.State);
        Assert.Equal("Expired", afterTheGrace.RawStatus);
        Assert.Equal(TimeSpan.FromHours(1), LemonSqueezyStatusReader.ExpiryGrace);
    }

    /// <summary>A checkout that never expires and has no order is pending, however old.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ACheckoutThatNeverExpiresWithoutAnOrder_StaysPending()
    {
        using var harness = await PreparedAsync(
            checkout: LemonSqueezySamples.Checkout(expiresAt: "null"), recorded: false);
        harness.Time.Advance(TimeSpan.FromDays(400));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
    }

    /// <summary>A late webhook that arrives after a pending read turns the next read into paid.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AnOrderRecordedLater_IsPaidOnTheNextRead()
    {
        using var harness = await PreparedAsync(recorded: false);

        var before = await StatusAsync(harness);
        await harness.Store.SetAsync(OrderKey, LemonSqueezySamples.OrderId, CancellationToken.None);
        var after = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, before.State);
        Assert.Equal(GatewayPaymentState.Paid, after.State);
    }

    /// <summary>
    /// Every order status other than paid is read from the exact word: pending and unknown words stay pending, a
    /// failed or fraudulent order is declined and its record is removed, a refunded order is declined and keeps its
    /// record for the retry of the last refund, and a part refunded order is pending with a warning and keeps it.
    /// </summary>
    /// <param name="word">The raw JSON fragment of the status.</param>
    /// <param name="state">The state it is reported as.</param>
    /// <param name="raw">The raw status that is reported.</param>
    /// <param name="removed">Whether the record of the order is removed.</param>
    /// <param name="warned">Whether a warning is logged.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("\"pending\"", GatewayPaymentState.Pending, "Pending", false, false)]
    [InlineData("\"failed\"", GatewayPaymentState.Declined, "Failed", true, true)]
    [InlineData("\"fraudulent\"", GatewayPaymentState.Declined, "Fraudulent", true, true)]
    [InlineData("\"refunded\"", GatewayPaymentState.Declined, "Refunded", false, true)]
    [InlineData("\"partial_refund\"", GatewayPaymentState.Pending, "PartialRefund", false, true)]
    [InlineData("\"Paid\"", GatewayPaymentState.Pending, "Unknown", false, false)]
    [InlineData("\"settled\"", GatewayPaymentState.Pending, "Unknown", false, false)]
    [InlineData("null", GatewayPaymentState.Pending, "Unknown", false, false)]
    public async Task GetStatusAsync_AnOrderThatIsNotPaid_IsReadFromTheExactWord(
        string word, GatewayPaymentState state, string raw, bool removed, bool warned)
    {
        using var harness = await PreparedAsync(order: LemonSqueezySamples.Order(status: word));

        var status = await StatusAsync(harness);

        Assert.Equal(state, status.State);
        Assert.Equal(raw, status.RawStatus);
        Assert.Null(status.TransactionId);
        Assert.Equal(removed, !harness.Store.Values.ContainsKey(OrderKey));
        Assert.Equal(warned, harness.Logger.Warnings.Count > 0);
    }

    /// <summary>
    /// An order that says paid but does not check out is pending with a warning and credits nothing: the wrong total,
    /// a total that is not the price of the checkout, another currency, the other mode, a total that is not a whole
    /// number, or another store.
    /// </summary>
    /// <param name="member">The member of the order that is wrong.</param>
    /// <param name="fragment">The raw JSON fragment it carries.</param>
    /// <param name="warning">The words the warning must contain.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("total", "2400", "not the amount the checkout asked for")]
    [InlineData("total", "2600", "not the amount the checkout asked for")]
    [InlineData("total", "0", "not the amount the checkout asked for")]
    [InlineData("total", "-2500", "not the amount the checkout asked for")]
    [InlineData("total", "2500.5", "not the amount the checkout asked for")]
    [InlineData("total", "\"2500\"", "not the amount the checkout asked for")]
    [InlineData("total", "2500.0", "not the amount the checkout asked for")]
    [InlineData("total", "null", "not the amount the checkout asked for")]
    [InlineData("total", "9223372036854775808", "not the amount the checkout asked for")]
    [InlineData("currency", "\"EUR\"", "another currency")]
    [InlineData("currency", "\"usd\"", "another currency")]
    [InlineData("currency", "\"USD \"", "another currency")]
    [InlineData("currency", "null", "another currency")]
    [InlineData("testMode", "false", "other mode")]
    [InlineData("testMode", "null", "other mode")]
    [InlineData("storeId", "99", "another store")]
    [InlineData("storeId", "null", "another store")]
    public async Task GetStatusAsync_APaidOrderThatDoesNotCheckOut_IsPendingWithAWarning(
        string member, string fragment, string warning)
    {
        using var harness = await PreparedAsync(order: member switch
        {
            "total" => LemonSqueezySamples.Order(total: fragment),
            "currency" => LemonSqueezySamples.Order(currency: fragment),
            "testMode" => LemonSqueezySamples.Order(testMode: fragment),
            "storeId" => LemonSqueezySamples.Order(storeId: fragment),
            _ => throw new ArgumentOutOfRangeException(nameof(member)),
        });

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.TransactionId);
        Assert.Null(status.AmountMinor);
        Assert.Contains(warning, Assert.Single(harness.Logger.Warnings), StringComparison.Ordinal);
    }

    /// <summary>An answer for another order is never believed.</summary>
    /// <param name="id">The raw JSON fragment of the order id.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("\"5678\"")]
    [InlineData("null")]
    public async Task GetStatusAsync_AnAnswerForAnotherOrder_IsPendingWithAWarning(string id)
    {
        using var harness = await PreparedAsync(order: LemonSqueezySamples.Order(id: id));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.TransactionId);
        Assert.Single(harness.Logger.Warnings);
    }

    /// <summary>
    /// An answer that is not the document the call promises, of another type or with an id that is not a string, is
    /// unreadable and raised, never read as a state.
    /// </summary>
    /// <param name="type">The resource type.</param>
    /// <param name="id">The raw JSON fragment of the order id.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("subscriptions", "\"1234\"")]
    [InlineData("orders", "1234")]
    public async Task GetStatusAsync_AnAnswerThatIsNotTheDocumentPromised_IsRaised(string type, string id)
    {
        using var harness = await PreparedAsync(order: LemonSqueezySamples.Order(id: id, type: type));

        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(() => StatusAsync(harness));

        Assert.Equal("Unreadable", failure.Kind.ToString());
    }

    /// <summary>An order Lemon Squeezy does not know is pending with a warning, and its record is kept.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ARecordedOrderThatIsUnknown_IsPendingWithAWarning()
    {
        using var harness = await PreparedAsync(
            order: LemonSqueezySamples.Error("Not Found"), orderStatus: HttpStatusCode.NotFound);

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Single(harness.Logger.Warnings, w => w.Contains("unknown", StringComparison.Ordinal));
        Assert.Contains(OrderKey, harness.Store.Values.Keys);
    }

    /// <summary>
    /// A checkout that is not the one asked for, is of another store or mode, or carries no order number of this plugin
    /// is not followed: pending with a warning, and no order is read.
    /// </summary>
    /// <param name="member">The member of the checkout that is wrong.</param>
    /// <param name="fragment">The raw JSON fragment it carries.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("id", "\"9c1d3f7a-2b4e-4d6a-8f10-3a5b7c9d1e2f\"")]
    [InlineData("id", "null")]
    [InlineData("storeId", "99")]
    [InlineData("testMode", "false")]
    [InlineData("testMode", "null")]
    [InlineData("custom", "[]")]
    [InlineData("custom", "{}")]
    [InlineData("custom", "{\"hostpanel_order\":1001}")]
    [InlineData("custom", "{\"hostpanel_order\":\" INV-1\"}")]
    [InlineData("custom", "{\"other\":\"INV-1001\"}")]
    public async Task GetStatusAsync_ACheckoutThatCannotBeFollowed_IsPendingWithAWarning(string member, string fragment)
    {
        using var harness = await PreparedAsync(checkout: member switch
        {
            "id" => LemonSqueezySamples.Checkout(id: fragment),
            "storeId" => LemonSqueezySamples.Checkout(storeId: fragment),
            "testMode" => LemonSqueezySamples.Checkout(testMode: fragment),
            "custom" => LemonSqueezySamples.Checkout(custom: fragment),
            _ => throw new ArgumentOutOfRangeException(nameof(member)),
        });

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Equal("Unknown", status.RawStatus);
        var warning = Assert.Single(harness.Logger.Warnings);
        Assert.Contains(LemonSqueezySamples.CheckoutId, warning, StringComparison.Ordinal);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, GatewayHarness.OrderPath));
    }

    /// <summary>A checkout Lemon Squeezy does not know is declined, like a payment that never completed.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AnUnknownCheckout_IsDeclined()
    {
        using var harness = new GatewayHarness();
        var notFound = LemonSqueezySamples.Error("Not Found");
        harness.Handler.Reply(HttpMethod.Get, GatewayHarness.CheckoutPath, HttpStatusCode.NotFound, notFound);

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Declined, status.State);
        Assert.Equal("NotFound", status.RawStatus);
        Assert.Single(harness.Handler.Requests);
    }

    /// <summary>An id that is not a checkout id is declined without asking Lemon Squeezy anything.</summary>
    /// <param name="id">The id.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("1234")]
    [InlineData("../v1/orders/1234")]
    [InlineData("not-a-uuid")]
    public async Task GetStatusAsync_AnIdThatIsNotACheckoutId_IsDeclinedWithoutACall(string id)
    {
        using var harness = new GatewayHarness();

        var status = await harness.Gateway.GetStatusAsync(id, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, status.State);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A blank id is a mistake of the caller and is refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ABlankId_IsRefused()
    {
        using var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.GetStatusAsync(" ", CancellationToken.None));
    }

    /// <summary>
    /// A checkout unknown under the key of the mode is declined, as the SDK reads a session the gateway does not know.
    /// The other mode's key is never tried, even when it is saved, so a test key never touches live and the reverse.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ACheckoutUnknownToTheMode_IsDeclinedWithoutTryingTheOtherKey()
    {
        using var harness = new GatewayHarness(GatewayHarness.LiveSettings);
        harness.Handler.Reply(
            HttpMethod.Get,
            GatewayHarness.CheckoutPath,
            HttpStatusCode.NotFound,
            LemonSqueezySamples.Error("Not Found"),
            GatewayHarness.TestApiKey);

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Declined, status.State);
        Assert.Equal("NotFound", status.RawStatus);
        Assert.Single(harness.Handler.Requests);
        Assert.DoesNotContain(
            harness.Handler.Requests, r => r.Headers["Authorization"].Contains(GatewayHarness.LiveApiKey));
    }

    /// <summary>
    /// A rate limit, a server fault, a refusal or an answer that cannot be read is raised on both calls and never read
    /// as a state.
    /// </summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="kind">The name of the failure kind.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "RateLimited")]
    [InlineData(HttpStatusCode.InternalServerError, "ServerError")]
    [InlineData(HttpStatusCode.BadGateway, "ServerError")]
    [InlineData(HttpStatusCode.Forbidden, "Unauthorized")]
    [InlineData(HttpStatusCode.Unauthorized, "Unauthorized")]
    public async Task GetStatusAsync_AFailureOfACall_IsRaisedNotReadAsAState(HttpStatusCode status, string kind)
    {
        using var onTheCheckout = new GatewayHarness();
        onTheCheckout.Handler.Reply(HttpMethod.Get, GatewayHarness.CheckoutPath, status, "<html>BODY-MARKER</html>");
        using var onTheOrder = await PreparedAsync(order: "<html>BODY-MARKER</html>", orderStatus: status);

        var first = await Assert.ThrowsAsync<LemonSqueezyApiException>(() => StatusAsync(onTheCheckout));
        var second = await Assert.ThrowsAsync<LemonSqueezyApiException>(() => StatusAsync(onTheOrder));

        Assert.Equal(kind, first.Kind.ToString());
        Assert.Equal(kind, second.Kind.ToString());
        Assert.DoesNotContain("BODY-MARKER", first.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("BODY-MARKER", second.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A call that is not answered in time is raised as a timeout, by the clock the gateway was given, with no inner
    /// exception and without a real wait.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ASilentLemonSqueezy_IsRaisedAsATimeoutByTheInjectedClock()
    {
        using var harness = new GatewayHarness();
        harness.Handler.Interrupt(HttpMethod.Get, GatewayHarness.CheckoutPath, FakeInterruptions.Silence);

        var call = StatusAsync(harness);
        harness.Time.Advance(TimeSpan.FromSeconds(29));
        Assert.False(call.IsCompleted);
        harness.Time.Advance(TimeSpan.FromSeconds(2));
        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(() => call);

        Assert.Equal("Timeout", failure.Kind.ToString());
        Assert.Null(failure.InnerException);
        Assert.Contains("timed out", Assert.Single(harness.Logger.Warnings), StringComparison.Ordinal);
    }

    /// <summary>
    /// A broken connection is raised as a transport failure that repeats nothing of the network error.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ABrokenConnection_IsRaisedWithoutTheNetworkDetail()
    {
        using var harness = new GatewayHarness();
        harness.Handler.Interrupt(HttpMethod.Get, GatewayHarness.CheckoutPath, FakeInterruptions.Transport);

        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(() => StatusAsync(harness));

        Assert.Equal("Transport", failure.Kind.ToString());
        Assert.Null(failure.InnerException);
        Assert.DoesNotContain(FakeInterruptions.ConnectionDetail, failure.ToString(), StringComparison.Ordinal);
        var detail = FakeInterruptions.ConnectionDetail;
        Assert.DoesNotContain(harness.Logger.Entries, e => e.Message.Contains(detail, StringComparison.Ordinal));
    }

    /// <summary>No log line of a status read carries the key or the webhook secret.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_Logging_NeverCarriesTheKeyOrTheSecret()
    {
        using var harness = await PreparedAsync(order: LemonSqueezySamples.Order(total: "1"));

        await StatusAsync(harness);

        Assert.NotEmpty(harness.Logger.Entries);
        Assert.DoesNotContain(
            harness.Logger.Entries,
            e => e.Message.Contains(GatewayHarness.TestApiKey, StringComparison.Ordinal)
                || e.Message.Contains(LemonSqueezySamples.WebhookSecret, StringComparison.Ordinal));
    }

    /// <summary>Live mode reads the order with the live key and compares the live flag.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_InLiveMode_ChecksTheLiveFlagAndStore()
    {
        var overrides = GatewayHarness.LiveWith((LemonSqueezyConfigKeys.Mode, "live"));
        using var harness = await PreparedAsync(
            order: LemonSqueezySamples.Order(storeId: "177", testMode: "false"),
            checkout: LemonSqueezySamples.Checkout(storeId: "177", testMode: "false"),
            overrides: overrides);

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.All(
            harness.Handler.Requests,
            r => Assert.Equal("Bearer " + GatewayHarness.LiveApiKey, r.Headers["Authorization"]));
    }

    /// <summary>
    /// A store that adds tax on top charges a total above the invoice. The order counts as paid for the subtotal, which
    /// is what the checkout asked for, and the answer carries that amount, not the total with the tax.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_TaxAddedOnTop_IsPaidForTheSubtotal()
    {
        using var harness = await PreparedAsync(
            order: LemonSqueezySamples.Order(total: "3000", subtotal: "2500", taxInclusive: "false"));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(2500, status.AmountMinor);
        Assert.Empty(harness.Logger.Warnings);
    }

    /// <summary>
    /// With tax added on top, a subtotal that is not the amount of the checkout is never paid, even when the total
    /// happens to equal it.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_TaxAddedOnTopAndAnotherSubtotal_IsPendingWithAWarning()
    {
        using var harness = await PreparedAsync(
            order: LemonSqueezySamples.Order(total: "2500", subtotal: "2400", taxInclusive: "false"));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Contains(harness.Logger.Warnings, w => w.Contains("tax left out", StringComparison.Ordinal));
    }

    /// <summary>With the tax inside the price the total is the amount, so a larger total is never paid.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_TaxInsideThePriceAndAnotherTotal_IsPending()
    {
        using var harness = await PreparedAsync(
            order: LemonSqueezySamples.Order(total: "3000", subtotal: "2500", taxInclusive: "true"));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
    }

    /// <summary>An order that does not say how it was priced is never paid, because its amount cannot be
    /// told.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AnOrderThatDoesNotSayHowItWasPriced_IsPending()
    {
        using var harness = await PreparedAsync(order: LemonSqueezySamples.Order(taxInclusive: "null"));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
    }
}
