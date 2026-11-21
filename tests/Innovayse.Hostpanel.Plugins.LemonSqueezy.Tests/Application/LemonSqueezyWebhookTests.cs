using System.Net;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Application;

/// <summary>
/// The webhook: it changes one thing, the recorded order of a checkout, only for a delivery that is signed and is an
/// order of the configured store and mode, and what it records is bounded.
/// </summary>
public sealed class LemonSqueezyWebhookTests
{
    /// <summary>The store key the sample order number is recorded under.</summary>
    private static readonly string OrderKey = LemonSqueezyOrderLink.StoreKey(LemonSqueezySamples.OrderNumber);

    /// <summary>Reads the text of a raw reply.</summary>
    /// <param name="reply">The reply.</param>
    /// <returns>The body as text.</returns>
    private static string TextOf(PluginReply reply)
    {
        return Encoding.UTF8.GetString(reply.RawBody.Span);
    }

    /// <summary>Delivers a body, signed with the secret of the harness, as the host would.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="body">The request body.</param>
    /// <returns>The reply.</returns>
    private static Task<PluginReply> DeliverAsync(GatewayHarness harness, string body)
    {
        return harness.Gateway.HandleAsync(LemonSqueezySamples.SignedDelivery(body), CancellationToken.None);
    }

    /// <summary>
    /// A signed order created for a checkout of the plugin is acknowledged and its order is recorded.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ASignedOrderOfACheckoutOfThePlugin_RecordsItsOrder()
    {
        using var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, LemonSqueezySamples.Webhook());

        Assert.Equal(PluginReplyKind.Raw, reply.Kind);
        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Equal("ok", TextOf(reply));
        Assert.Equal("text/plain; charset=utf-8", reply.ContentType);
        Assert.Equal(LemonSqueezySamples.OrderId, harness.Store.Values[OrderKey]);
        Assert.Empty(harness.Logger.Warnings);
    }

    /// <summary>
    /// The store holds one key per payment attempt, derived from the order number, and no index of them, so there is no
    /// shared value to overwrite.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_SeveralOrders_UseOneKeyEachAndNoIndex()
    {
        using var harness = new GatewayHarness();

        for (var i = 1; i <= 3; i++)
        {
            var custom = "{\"hostpanel_order\":\"INV-" + i + "\"}";
            await DeliverAsync(harness, LemonSqueezySamples.Webhook(custom: custom, id: "\"" + (100 + i) + "\""));
        }

        Assert.Equal(3, harness.Store.Values.Count);
        Assert.Equal(3, harness.Store.Writes);
        const string prefix = "set lsq:order:";
        Assert.All(harness.Store.Operations, op => Assert.StartsWith(prefix, op, StringComparison.Ordinal));
        Assert.Equal("102", harness.Store.Values[LemonSqueezyOrderLink.StoreKey("INV-2")]);
        Assert.Contains(LemonSqueezyOrderLink.StoreKey("INV-2"), harness.Store.Values.Keys);
    }

    /// <summary>
    /// A request that is not signed, or whose signature is wrong, is refused and writes nothing: a missing header, the
    /// signature of another secret, of another body, in upper case, empty, or sent twice.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AnUnsignedOrBadlySignedRequest_IsRefusedAndWritesNothing()
    {
        using var harness = new GatewayHarness();
        var body = LemonSqueezySamples.Webhook();
        var signature = LemonSqueezySamples.Sign(body);
        var twice = LemonSqueezySamples.Delivery(body, signature);
        var twiceHeaders = new Dictionary<string, IReadOnlyList<string>> { ["X-Signature"] = [signature, signature] };
        var sentTwice = new PluginCall
        {
            Area = twice.Area,
            Method = twice.Method,
            Route = twice.Route,
            Language = twice.Language,
            Caller = twice.Caller,
            Host = twice.Host,
            Store = twice.Store,
            Headers = twiceHeaders,
            Body = twice.Body,
            ContentType = twice.ContentType,
        };
        var calls = new[]
        {
            LemonSqueezySamples.Delivery(body, null),
            LemonSqueezySamples.Delivery(body, LemonSqueezySamples.Sign(body, "another-secret")),
            LemonSqueezySamples.Delivery(body, LemonSqueezySamples.Sign(body + " ")),
            LemonSqueezySamples.Delivery(body, signature.ToUpperInvariant()),
            LemonSqueezySamples.Delivery(body, string.Empty),
            LemonSqueezySamples.Delivery(body, "sha256=" + signature),
            LemonSqueezySamples.Delivery(body, signature, headerName: "X-Other-Signature"),
            sentTwice,
        };

        foreach (var call in calls)
        {
            var reply = await harness.Gateway.HandleAsync(call, CancellationToken.None);

            Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
            Assert.Equal("Invalid webhook", TextOf(reply));
        }

        Assert.Empty(harness.Store.Values);
        Assert.Equal(0, harness.Store.Writes);
        Assert.Equal(calls.Length, harness.Logger.Warnings.Count);
    }

    /// <summary>The header name is matched without regard to case, as the host may forward it in any case.</summary>
    /// <param name="headerName">The header name as forwarded.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("X-Signature")]
    [InlineData("x-signature")]
    [InlineData("X-SIGNATURE")]
    public async Task HandleAsync_TheSignatureHeaderInAnyCase_IsAccepted(string headerName)
    {
        using var harness = new GatewayHarness();
        var body = LemonSqueezySamples.Webhook();
        var headers = new Dictionary<string, IReadOnlyList<string>> { [headerName] = [LemonSqueezySamples.Sign(body)] };
        var call = new PluginCall
        {
            Area = PluginArea.Callback,
            Method = PluginRouteMethod.Post,
            Route = "/webhook",
            Language = "en",
            Caller = new PluginCaller { UserRef = "callback" },
            Host = new FakePluginHost(),
            Store = new FakePluginStore(),
            Headers = headers,
            Body = Encoding.UTF8.GetBytes(body),
        };

        var reply = await harness.Gateway.HandleAsync(call, CancellationToken.None);

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Single(harness.Store.Values);
    }

    /// <summary>A body that was changed after it was signed is refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ABodyChangedAfterSigning_IsRefused()
    {
        using var harness = new GatewayHarness();
        var body = LemonSqueezySamples.Webhook();
        var changed = body.Replace("\"id\":\"1234\"", "\"id\":\"9999\"", StringComparison.Ordinal);
        var call = LemonSqueezySamples.Delivery(changed, LemonSqueezySamples.Sign(body));

        var reply = await harness.Gateway.HandleAsync(call, CancellationToken.None);

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>
    /// A signed delivery of another store or another mode, of no resource type of an order, or with no usable order id
    /// is refused and writes nothing.
    /// </summary>
    /// <param name="member">The member of the delivery that is wrong.</param>
    /// <param name="fragment">The raw JSON fragment it carries.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("storeId", "99")]
    [InlineData("storeId", "null")]
    [InlineData("storeId", "\"77\"")]
    [InlineData("mode", "false")]
    [InlineData("mode", "null")]
    [InlineData("type", "subscriptions")]
    [InlineData("id", "\"abc\"")]
    [InlineData("id", "\"01\"")]
    [InlineData("id", "null")]
    public async Task HandleAsync_ADeliveryThatIsNotAnOrderOfTheStoreAndMode_IsRefusedAndWritesNothing(
        string member, string fragment)
    {
        using var harness = new GatewayHarness();
        var body = member switch
        {
            "storeId" => LemonSqueezySamples.Webhook(storeId: fragment),
            "mode" => LemonSqueezySamples.Webhook(metaTestMode: fragment),
            "type" => LemonSqueezySamples.Webhook(type: fragment),
            "id" => LemonSqueezySamples.Webhook(id: fragment),
            _ => throw new ArgumentOutOfRangeException(nameof(member)),
        };

        var reply = await DeliverAsync(harness, body);

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.Empty(harness.Store.Values);
        Assert.Single(harness.Logger.Warnings);
    }

    /// <summary>A delivery whose id is not a string is unreadable and refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ADeliveryWithANumberAsItsId_IsRefused()
    {
        using var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, LemonSqueezySamples.Webhook(id: "1234"));

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>A live mode plugin records a delivery of live mode and refuses one of test mode.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_InLiveMode_RecordsLiveDeliveriesAndRefusesTestOnes()
    {
        using var harness = new GatewayHarness(GatewayHarness.LiveWith((LemonSqueezyConfigKeys.Mode, "live")));

        var test = await DeliverAsync(harness, LemonSqueezySamples.Webhook());
        var live = await DeliverAsync(harness, LemonSqueezySamples.Webhook(metaTestMode: "false", storeId: "177"));

        Assert.Equal((int)HttpStatusCode.BadRequest, test.Status);
        Assert.Equal((int)HttpStatusCode.OK, live.Status);
        Assert.Single(harness.Store.Values);
    }

    /// <summary>
    /// An order that was not made through a checkout of the plugin is acknowledged and not recorded, so the other
    /// orders of the store never use up the store of the plugin.
    /// </summary>
    /// <param name="custom">The raw JSON fragment of the custom data.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("{\"customer_id\":25}")]
    [InlineData("{\"hostpanel_order\":1001}")]
    [InlineData("{\"hostpanel_order\":\"\"}")]
    [InlineData("{\"hostpanel_order\":\" INV-1\"}")]
    public async Task HandleAsync_AnOrderThatIsNotOfThePlugin_IsAcknowledgedAndNotRecorded(string custom)
    {
        using var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, LemonSqueezySamples.Webhook(custom: custom));

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Empty(harness.Store.Values);
        Assert.Equal(0, harness.Store.Writes);
    }

    /// <summary>
    /// An event the plugin does not act on is acknowledged, and nothing is written, whatever the case.
    /// </summary>
    /// <param name="eventName">The raw JSON fragment of the event name.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("\"subscription_created\"")]
    [InlineData("\"ORDER_CREATED\"")]
    [InlineData("\"order_created \"")]
    [InlineData("null")]
    public async Task HandleAsync_AnEventThePluginDoesNotActOn_IsAcknowledgedAndWritesNothing(string eventName)
    {
        using var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, LemonSqueezySamples.Webhook(eventName: eventName));

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>An order that failed or was judged fraudulent can never be paid or refunded: no key for it.</summary>
    /// <param name="status">The raw JSON fragment of the order status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("\"failed\"")]
    [InlineData("\"fraudulent\"")]
    public async Task HandleAsync_AnOrderThatCanNeverBePaid_IsAcknowledgedAndNotRecorded(string status)
    {
        using var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, LemonSqueezySamples.Webhook(status: status));

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>
    /// The same delivery again is acknowledged and writes nothing, and a new order for the same checkout replaces the
    /// earlier one, with a line in the log.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ARedeliveryAndANewOrder_WriteOnlyWhatChanged()
    {
        using var harness = new GatewayHarness();

        await DeliverAsync(harness, LemonSqueezySamples.Webhook());
        var afterTheFirst = harness.Store.Writes;
        var again = await DeliverAsync(harness, LemonSqueezySamples.Webhook());
        var afterTheRedelivery = harness.Store.Writes;
        var replaced = await DeliverAsync(harness, LemonSqueezySamples.Webhook(id: "\"5678\""));

        Assert.Equal((int)HttpStatusCode.OK, again.Status);
        Assert.Equal(afterTheFirst, afterTheRedelivery);
        Assert.Equal((int)HttpStatusCode.OK, replaced.Status);
        Assert.Equal(afterTheRedelivery + 1, harness.Store.Writes);
        Assert.Equal("5678", harness.Store.Values[OrderKey]);
        var information = Assert.Single(harness.Logger.Entries, e => e.Level == LogLevel.Information);
        Assert.Contains("replaced", information.Message, StringComparison.Ordinal);
    }

    /// <summary>A refund notice fills a gap and never replaces the order a checkout already names.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_APartialRefundNotice_FillsAGapAndNeverReplaces()
    {
        using var harness = new GatewayHarness();
        var refunded = LemonSqueezySamples.Webhook(eventName: "\"order_refunded\"", status: "\"partial_refund\"");

        await DeliverAsync(harness, refunded);
        var filled = harness.Store.Values[OrderKey];
        await DeliverAsync(harness, LemonSqueezySamples.Webhook());
        await DeliverAsync(harness, LemonSqueezySamples.Webhook(id: "\"5678\""));
        await DeliverAsync(
            harness,
            LemonSqueezySamples.Webhook(eventName: "\"order_refunded\"", status: "\"partial_refund\"", id: "\"9999\""));

        Assert.Equal(LemonSqueezySamples.OrderId, filled);
        Assert.Equal("5678", harness.Store.Values[OrderKey]);
        Assert.Equal(PluginStoreLimits.MaxTimeToLive, harness.Store.Lifetimes[OrderKey]);
    }

    /// <summary>
    /// A full refund keeps the record of the order, because the host may retry the last refund after its answer was
    /// lost and must still find the order, and keeps it for the longest time the store keeps a value; a notice for
    /// another order never replaces it.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AFullRefundNotice_KeepsTheRecordOfTheOrder()
    {
        using var harness = new GatewayHarness();
        await DeliverAsync(harness, LemonSqueezySamples.Webhook());
        var other = LemonSqueezySamples.Webhook(
            eventName: "\"order_refunded\"", status: "\"refunded\"", id: "\"9999\"");
        var full = LemonSqueezySamples.Webhook(eventName: "\"order_refunded\"", status: "\"refunded\"");

        await DeliverAsync(harness, other);
        var reply = await DeliverAsync(harness, full);

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Equal(LemonSqueezySamples.OrderId, harness.Store.Values[OrderKey]);
        Assert.Equal(PluginStoreLimits.MaxTimeToLive, harness.Store.Lifetimes[OrderKey]);
        Assert.DoesNotContain(harness.Store.Operations, op => op.StartsWith("remove", StringComparison.Ordinal));
    }

    /// <summary>A full refund notice for an order nothing was recorded for fills the gap.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AFullRefundNoticeForAnUnrecordedOrder_FillsTheGap()
    {
        using var harness = new GatewayHarness();

        var reply = await DeliverAsync(
            harness, LemonSqueezySamples.Webhook(eventName: "\"order_refunded\"", status: "\"refunded\""));

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Equal(LemonSqueezySamples.OrderId, harness.Store.Values[OrderKey]);
    }

    /// <summary>
    /// An order_created delivery that is replayed late, after a later order was recorded for the same checkout, never
    /// puts the earlier order back.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AReplayOfAnEarlierOrder_NeverReplacesALaterOne()
    {
        using var harness = new GatewayHarness();
        await DeliverAsync(harness, LemonSqueezySamples.Webhook(id: "\"5678\""));
        var writes = harness.Store.Writes;

        var reply = await DeliverAsync(harness, LemonSqueezySamples.Webhook());

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Equal("5678", harness.Store.Values[OrderKey]);
        Assert.Equal(writes, harness.Store.Writes);
        Assert.DoesNotContain(harness.Logger.Entries, e => e.Level == LogLevel.Information);
    }

    /// <summary>A body that is not a JSON delivery, however it is signed, is refused.</summary>
    /// <param name="body">The signed body.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("\"text\"")]
    [InlineData("{\"meta\":[],\"data\":[]}")]
    public async Task HandleAsync_ASignedBodyThatIsNotADelivery_IsRefused(string body)
    {
        using var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, body);

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>A body above the cap is refused, even when it is signed, before it is read.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ABodyAboveTheCap_IsRefusedEvenWhenSigned()
    {
        using var harness = new GatewayHarness();
        var body = LemonSqueezySamples.Webhook().TrimEnd('}') + ",\"padding\":\""
            + new string('x', LemonSqueezyWebhookEndpoint.MaxBodyBytes) + "\"}";

        var reply = await DeliverAsync(harness, body);

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.Contains("larger than", Assert.Single(harness.Logger.Warnings), StringComparison.Ordinal);
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>A store that refuses the write is answered 503, so Lemon Squeezy delivers the order again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AStoreThatRefusesTheWrite_IsAnswered503()
    {
        using var harness = new GatewayHarness();
        harness.Store.FailWrites = true;

        var reply = await DeliverAsync(harness, LemonSqueezySamples.Webhook());

        Assert.Equal((int)HttpStatusCode.ServiceUnavailable, reply.Status);
        Assert.Equal("Try again later", TextOf(reply));
        var warning = Assert.Single(harness.Logger.Warnings);
        Assert.Contains("store is full", warning, StringComparison.Ordinal);
    }

    /// <summary>
    /// The throughput limit is the quota of the store: once it holds as many keys as the host allows, a new order is
    /// answered 503 and the orders that were recorded stay recorded.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AFullStore_IsAnswered503AndKeepsWhatItHolds()
    {
        using var harness = new GatewayHarness();
        harness.Store.MaxKeys = 2;
        var replies = new List<int>();

        foreach (var number in new[] { "INV-1", "INV-2", "INV-3" })
        {
            var custom = "{\"hostpanel_order\":\"" + number + "\"}";
            replies.Add((await DeliverAsync(harness, LemonSqueezySamples.Webhook(custom: custom))).Status);
        }

        Assert.Equal(new[] { 200, 200, 503 }, replies.ToArray());
        Assert.Equal(2, harness.Store.Values.Count);
    }

    /// <summary>
    /// A plugin without a signing secret, or without a usable store and mode, can verify nothing and says so.
    /// </summary>
    /// <param name="key">The setting that is missing.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(LemonSqueezyConfigKeys.WebhookSecret)]
    [InlineData(LemonSqueezyConfigKeys.TestStoreId)]
    [InlineData(LemonSqueezyConfigKeys.Mode)]
    public async Task HandleAsync_APluginThatCannotVerify_RefusesEveryDelivery(string key)
    {
        var value = key == LemonSqueezyConfigKeys.Mode ? "production" : null;
        using var harness = new GatewayHarness(new Dictionary<string, string?> { [key] = value });

        var reply = await DeliverAsync(harness, LemonSqueezySamples.Webhook());

        Assert.Equal((int)HttpStatusCode.BadRequest, reply.Status);
        Assert.Equal("Webhook is not configured", TextOf(reply));
        Assert.Empty(harness.Store.Values);
        Assert.Contains("cannot be verified", Assert.Single(harness.Logger.Warnings), StringComparison.Ordinal);
    }

    /// <summary>
    /// A call that is not the declared callback route is answered with a problem, whatever it carries.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ACallThatIsNotTheCallbackRoute_IsAProblem()
    {
        using var harness = new GatewayHarness();
        var body = LemonSqueezySamples.Webhook();

        var signature = LemonSqueezySamples.Sign(body);
        var clientCall = LemonSqueezySamples.Delivery(body, signature, PluginArea.Client);
        var otherRoute = LemonSqueezySamples.Delivery(body, signature, route: "/other");

        var wrongArea = await harness.Gateway.HandleAsync(clientCall, CancellationToken.None);
        var wrongRoute = await harness.Gateway.HandleAsync(otherRoute, CancellationToken.None);

        Assert.Equal(PluginReplyKind.Problem, wrongArea.Kind);
        Assert.Equal((int)HttpStatusCode.NotFound, wrongArea.Status);
        Assert.Equal(PluginReplyKind.Problem, wrongRoute.Kind);
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>No log line of a delivery carries the signing secret, a signature or the key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_Logging_NeverCarriesTheSecretTheSignatureOrTheKey()
    {
        using var harness = new GatewayHarness();
        var body = LemonSqueezySamples.Webhook();
        var forged = LemonSqueezySamples.Delivery(body, LemonSqueezySamples.Sign(body, "another-secret"));
        await harness.Gateway.HandleAsync(forged, CancellationToken.None);
        await DeliverAsync(harness, LemonSqueezySamples.Webhook(storeId: "99"));

        Assert.NotEmpty(harness.Logger.Warnings);
        Assert.DoesNotContain(
            harness.Logger.Entries,
            e => e.Message.Contains(LemonSqueezySamples.WebhookSecret, StringComparison.Ordinal)
                || e.Message.Contains(LemonSqueezySamples.Sign(body), StringComparison.Ordinal)
                || e.Message.Contains(GatewayHarness.TestApiKey, StringComparison.Ordinal));
    }

    /// <summary>The webhook never reads the host facts of the call, which a callback does not have.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ADelivery_NeverTouchesTheHostFactsOfTheCall()
    {
        using var harness = new GatewayHarness();

        var reply = await DeliverAsync(harness, LemonSqueezySamples.Webhook());

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
    }

    /// <summary>A missing call is a programming error and is refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ANullCall_IsRefused()
    {
        using var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => harness.Gateway.HandleAsync(null!, CancellationToken.None));
    }

    /// <summary>
    /// A newly recorded order asks the host to read the payment of the checkout the payment was created with, once: a
    /// replay of the same delivery asks nothing, and a later order of the same checkout asks again.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ANewOrder_AsksTheHostToReadThePaymentOnce()
    {
        using var harness = new GatewayHarness();
        var host = new RecordingPaymentHost();
        await harness.Store.SetAsync(
            LemonSqueezyOrderLink.CheckoutKey(LemonSqueezySamples.OrderNumber),
            LemonSqueezySamples.CheckoutId,
            CancellationToken.None);
        var created = LemonSqueezySamples.Webhook();

        var first = await harness.Gateway.HandleAsync(
            LemonSqueezySamples.SignedDelivery(created, host), CancellationToken.None);
        var replay = await harness.Gateway.HandleAsync(
            LemonSqueezySamples.SignedDelivery(created, host), CancellationToken.None);

        Assert.Equal((int)HttpStatusCode.OK, first.Status);
        Assert.Equal((int)HttpStatusCode.OK, replay.Status);
        Assert.Equal(new[] { LemonSqueezySamples.CheckoutId }, host.Requests.ToArray());

        var later = LemonSqueezySamples.Webhook(id: "\"5678\"");
        await harness.Gateway.HandleAsync(LemonSqueezySamples.SignedDelivery(later, host), CancellationToken.None);

        Assert.Equal(2, host.Requests.Count);
        Assert.Equal(LemonSqueezySamples.CheckoutId, host.Requests[1]);
        Assert.Equal(0, harness.Handler.Requests.Count);
    }

    /// <summary>
    /// An order whose checkout is no longer remembered is recorded and acknowledged, and the host is not asked: its
    /// polling settles the payment.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AnOrderWhoseCheckoutIsNoLongerRemembered_IsRecordedAndAsksNothing()
    {
        using var harness = new GatewayHarness();
        var host = new RecordingPaymentHost();

        var reply = await harness.Gateway.HandleAsync(
            LemonSqueezySamples.SignedDelivery(LemonSqueezySamples.Webhook(), host), CancellationToken.None);

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Equal(LemonSqueezySamples.OrderId, harness.Store.Values[OrderKey]);
        Assert.Empty(host.Requests);
        Assert.Contains(
            harness.Logger.Entries,
            e => e.Level == LogLevel.Information
                && e.Message.Contains("no longer remembered", StringComparison.Ordinal));
    }

    /// <summary>A refund notice, a failed order and a refused delivery never ask the host to read anything.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ARefundNoticeAFailedOrderAndARefusedDelivery_AskNothing()
    {
        using var harness = new GatewayHarness();
        var host = new RecordingPaymentHost();
        await harness.Store.SetAsync(
            LemonSqueezyOrderLink.CheckoutKey(LemonSqueezySamples.OrderNumber),
            LemonSqueezySamples.CheckoutId,
            CancellationToken.None);
        var refund = LemonSqueezySamples.Webhook(eventName: "\"order_refunded\"", status: "\"partial_refund\"");
        var failed = LemonSqueezySamples.Webhook(status: "\"failed\"");

        await harness.Gateway.HandleAsync(LemonSqueezySamples.SignedDelivery(refund, host), CancellationToken.None);
        await harness.Gateway.HandleAsync(LemonSqueezySamples.SignedDelivery(failed, host), CancellationToken.None);
        await harness.Gateway.HandleAsync(
            LemonSqueezySamples.Delivery(LemonSqueezySamples.Webhook(), null, host: host), CancellationToken.None);

        Assert.Empty(host.Requests);
    }

    /// <summary>A host without the payment API still gets its delivery acknowledged and the order recorded.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AHostWithoutThePaymentApi_StillRecordsAndAcknowledges()
    {
        using var harness = new GatewayHarness();
        await harness.Store.SetAsync(
            LemonSqueezyOrderLink.CheckoutKey(LemonSqueezySamples.OrderNumber),
            LemonSqueezySamples.CheckoutId,
            CancellationToken.None);

        var reply = await DeliverAsync(harness, LemonSqueezySamples.Webhook());

        Assert.Equal((int)HttpStatusCode.OK, reply.Status);
        Assert.Equal(LemonSqueezySamples.OrderId, harness.Store.Values[OrderKey]);
    }

    /// <summary>
    /// A store that is full answers 503 and does not ask the host anything, because nothing was recorded.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AStoreThatRefusesTheWrite_AsksTheHostNothing()
    {
        using var harness = new GatewayHarness();
        var host = new RecordingPaymentHost();
        harness.Store.FailWrites = true;

        var reply = await harness.Gateway.HandleAsync(
            LemonSqueezySamples.SignedDelivery(LemonSqueezySamples.Webhook(), host), CancellationToken.None);

        Assert.Equal((int)HttpStatusCode.ServiceUnavailable, reply.Status);
        Assert.Empty(host.Requests);
    }
}
