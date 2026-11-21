using System.Net;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Http;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Infrastructure.Http;

/// <summary>
/// The API client: how it authenticates, what a failure reveals, what it does with a slow, huge, foreign or unreadable
/// answer, and how it reads what Lemon Squeezy sends.
/// </summary>
public sealed class LemonSqueezyApiClientTests
{
    /// <summary>The path of the sample order.</summary>
    private const string OrderPath = "/v1/orders/1234";

    /// <summary>A read carries the key in the Authorization header, asks for JSON:API and sends no body.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrderAsync_TheRequest_IsAuthorisedAndAsksForJsonApi()
    {
        using var rig = new ApiClientRig();
        rig.Handler.Reply(HttpMethod.Get, OrderPath, HttpStatusCode.OK, LemonSqueezySamples.Order());

        var order = await rig.Client.GetOrderAsync("1234", CancellationToken.None);

        var request = Assert.Single(rig.Handler.Requests);
        Assert.Equal("api.lemonsqueezy.com", request.Host);
        Assert.Equal("Bearer " + ApiClientRig.ApiKey, request.Headers["Authorization"]);
        Assert.Contains("application/vnd.api+json", request.Headers["Accept"], StringComparison.Ordinal);
        Assert.DoesNotContain("Content-Type", request.Headers.Keys);
        Assert.Equal(string.Empty, request.Body);
        Assert.NotNull(order);
    }

    /// <summary>An order is read member by member as Lemon Squeezy documents it.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrderAsync_AnOrder_IsReadMemberByMember()
    {
        using var rig = new ApiClientRig();
        rig.Handler.Reply(HttpMethod.Get, OrderPath, HttpStatusCode.OK, LemonSqueezySamples.Order(refunded: "300"));

        var order = await rig.Client.GetOrderAsync("1234", CancellationToken.None);

        Assert.Equal(new LemonSqueezyOrder("1234", 77, "paid", "USD", 2500, 300, true, 2500, true), order);
    }

    /// <summary>
    /// A checkout is read member by member, with the order number from the custom data and the expiry.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetCheckoutAsync_ACheckout_IsReadMemberByMember()
    {
        using var rig = new ApiClientRig();
        var path = "/v1/checkouts/" + LemonSqueezySamples.CheckoutId;
        rig.Handler.Reply(HttpMethod.Get, path, HttpStatusCode.OK, LemonSqueezySamples.Checkout());

        var checkout = await rig.Client.GetCheckoutAsync(LemonSqueezySamples.CheckoutId, CancellationToken.None);

        var expected = new LemonSqueezyCheckout(
            LemonSqueezySamples.CheckoutId,
            77,
            88,
            2500,
            true,
            new DateTimeOffset(2026, 11, 13, 10, 0, 0, TimeSpan.Zero),
            LemonSqueezySamples.CheckoutUrl,
            "INV-1001");
        Assert.Equal(expected, checkout);
    }

    /// <summary>
    /// The custom data is read only as a string under the agreed name: an empty array, a number or another name gives
    /// no order number.
    /// </summary>
    /// <param name="custom">The raw JSON fragment of the custom data.</param>
    /// <param name="expected">The order number, or <see langword="null"/>.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("{\"hostpanel_order\":\"INV-7\"}", "INV-7")]
    [InlineData("[]", null)]
    [InlineData("{}", null)]
    [InlineData("null", null)]
    [InlineData("{\"hostpanel_order\":7}", null)]
    [InlineData("{\"Hostpanel_Order\":\"INV-7\"}", null)]
    [InlineData("\"INV-7\"", null)]
    public async Task GetCheckoutAsync_TheCustomData_YieldsOnlyAStringOrderNumber(string custom, string? expected)
    {
        using var rig = new ApiClientRig();
        rig.Handler.Reply(
            HttpMethod.Get,
            "/v1/checkouts/" + LemonSqueezySamples.CheckoutId,
            HttpStatusCode.OK,
            LemonSqueezySamples.Checkout(custom: custom));

        var checkout = await rig.Client.GetCheckoutAsync(LemonSqueezySamples.CheckoutId, CancellationToken.None);

        Assert.Equal(expected, checkout?.OrderNumber);
    }

    /// <summary>An expiry that is null is none, and one that is not a time makes the answer unreadable.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetCheckoutAsync_TheExpiry_IsNullWhenNullAndUnreadableWhenNotATime()
    {
        using var rig = new ApiClientRig();
        var path = "/v1/checkouts/" + LemonSqueezySamples.CheckoutId;
        rig.Handler.Reply(HttpMethod.Get, path, HttpStatusCode.OK, LemonSqueezySamples.Checkout(expiresAt: "null"));
        rig.Handler.Reply(
            HttpMethod.Get, path, HttpStatusCode.OK, LemonSqueezySamples.Checkout(expiresAt: "\"tomorrow\""));

        var never = await rig.Client.GetCheckoutAsync(LemonSqueezySamples.CheckoutId, CancellationToken.None);
        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.GetCheckoutAsync(LemonSqueezySamples.CheckoutId, CancellationToken.None));

        Assert.Null(never?.ExpiresAt);
        Assert.Equal("Unreadable", failure.Kind.ToString());
    }

    /// <summary>
    /// An amount is read as a whole number exactly: a fraction, a string, a number too large, a boolean or nothing is
    /// not an amount and is never rounded or wrapped.
    /// </summary>
    /// <param name="total">The raw JSON fragment of the total.</param>
    /// <param name="expected">The amount, or <see langword="null"/>.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("2500", 2500L)]
    [InlineData("-5", -5L)]
    [InlineData("9223372036854775807", long.MaxValue)]
    [InlineData("2500.0", null)]
    [InlineData("2500.5", null)]
    [InlineData("2.5e3", null)]
    [InlineData("\"2500\"", null)]
    [InlineData("true", null)]
    [InlineData("null", null)]
    [InlineData("9223372036854775808", null)]
    public async Task GetOrderAsync_AnAmount_IsReadAsAWholeNumberExactly(string total, long? expected)
    {
        using var rig = new ApiClientRig();
        rig.Handler.Reply(HttpMethod.Get, OrderPath, HttpStatusCode.OK, LemonSqueezySamples.Order(total: total));

        var order = await rig.Client.GetOrderAsync("1234", CancellationToken.None);

        Assert.Equal(expected, order?.TotalMinor);
    }

    /// <summary>A missing resource is no resource for a read, and a failure for a create and a refund.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task NotFound_ForAReadAnswersNullAndForAWriteIsRaised()
    {
        using var rig = new ApiClientRig();
        var notFound = LemonSqueezySamples.Error("Not Found");
        rig.Handler.Reply(HttpMethod.Get, OrderPath, HttpStatusCode.NotFound, notFound);
        rig.Handler.Reply(
            HttpMethod.Get, "/v1/checkouts/" + LemonSqueezySamples.CheckoutId, HttpStatusCode.NotFound, notFound);
        rig.Handler.Reply(HttpMethod.Post, OrderPath + "/refund", HttpStatusCode.NotFound, notFound);
        rig.Handler.Reply(HttpMethod.Post, "/v1/checkouts", HttpStatusCode.NotFound, notFound);
        var order = new LemonSqueezyCheckoutOrder(
            "INV-1", 100, "https://panel.example.test/r", "name", 77, 88, true, DateTimeOffset.UnixEpoch, null, null,
            null);

        Assert.Null(await rig.Client.GetOrderAsync("1234", CancellationToken.None));
        Assert.Null(await rig.Client.GetCheckoutAsync(LemonSqueezySamples.CheckoutId, CancellationToken.None));
        var refund = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.RefundOrderAsync("1234", 100, CancellationToken.None));
        var create = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.CreateCheckoutAsync(order, CancellationToken.None));

        Assert.Equal("NotFound", refund.Kind.ToString());
        Assert.Equal("NotFound", create.Kind.ToString());
    }

    /// <summary>Each failure status is classified by its own kind, and a transient one is raised, not hidden.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="kind">The name of the failure kind.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "Refused")]
    [InlineData(HttpStatusCode.Unauthorized, "Unauthorized")]
    [InlineData(HttpStatusCode.Forbidden, "Unauthorized")]
    [InlineData(HttpStatusCode.UnprocessableEntity, "Refused")]
    [InlineData(HttpStatusCode.MethodNotAllowed, "Refused")]
    [InlineData(HttpStatusCode.Gone, "UnexpectedStatus")]
    [InlineData(HttpStatusCode.Conflict, "UnexpectedStatus")]
    [InlineData(HttpStatusCode.PaymentRequired, "UnexpectedStatus")]
    [InlineData(HttpStatusCode.RequestTimeout, "UnexpectedStatus")]
    [InlineData(HttpStatusCode.Found, "UnexpectedStatus")]
    [InlineData(HttpStatusCode.NotFound, "NotFound")]
    [InlineData(HttpStatusCode.TooManyRequests, "RateLimited")]
    [InlineData(HttpStatusCode.InternalServerError, "ServerError")]
    [InlineData(HttpStatusCode.BadGateway, "ServerError")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "ServerError")]
    [InlineData(HttpStatusCode.GatewayTimeout, "ServerError")]
    public async Task Failure_EachStatus_HasItsKind(HttpStatusCode status, string kind)
    {
        using var rig = new ApiClientRig();
        rig.Handler.Reply(HttpMethod.Post, OrderPath + "/refund", status, "<html>BODY-MARKER</html>");

        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.RefundOrderAsync("1234", 100, CancellationToken.None));

        Assert.Equal(kind, failure.Kind.ToString());
        Assert.Equal(status, failure.HttpStatus);
        Assert.Null(failure.Title);
        Assert.Null(failure.Pointer);
        Assert.DoesNotContain("BODY-MARKER", failure.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Only a failure that proves the request changed nothing says so: a refusal, a missing resource or a key that may
    /// not do it. A rate limit, a server fault, a request timeout, a status that is not followed and an unreadable
    /// answer prove nothing.
    /// </summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="provesNoEffect">Whether the failure proves the request had no effect.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity, true)]
    [InlineData(HttpStatusCode.BadRequest, true)]
    [InlineData(HttpStatusCode.MethodNotAllowed, true)]
    [InlineData(HttpStatusCode.Gone, false)]
    [InlineData(HttpStatusCode.Unauthorized, true)]
    [InlineData(HttpStatusCode.NotFound, true)]
    [InlineData(HttpStatusCode.TooManyRequests, false)]
    [InlineData(HttpStatusCode.InternalServerError, false)]
    [InlineData(HttpStatusCode.RequestTimeout, false)]
    [InlineData(HttpStatusCode.Found, false)]
    public async Task Failure_EachKind_SaysWhetherItProvesTheRequestHadNoEffect(
        HttpStatusCode status, bool provesNoEffect)
    {
        using var rig = new ApiClientRig();
        rig.Handler.Reply(HttpMethod.Post, OrderPath + "/refund", status, "{}");

        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.RefundOrderAsync("1234", 100, CancellationToken.None));

        Assert.Equal(provesNoEffect, failure.ProvesNoEffect);
    }

    /// <summary>
    /// A failure repeats only a title and a pointer that are on the allow list: the free text, a title that is not
    /// listed and a pointer that is not listed never reach the message or the log, and neither does the key.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Failure_TheTitleAndThePointer_AreRepeatedOnlyFromTheAllowList()
    {
        using var rig = new ApiClientRig();
        rig.Handler.Reply(
            HttpMethod.Get, OrderPath, HttpStatusCode.Unauthorized, LemonSqueezySamples.Error("Unauthorized"));
        rig.Handler.Reply(
            HttpMethod.Get,
            OrderPath,
            HttpStatusCode.Unauthorized,
            LemonSqueezySamples.Error("I Am A Teapot", "/data/attributes/secret"));
        rig.Handler.Reply(
            HttpMethod.Get,
            OrderPath,
            HttpStatusCode.Unauthorized,
            LemonSqueezySamples.Error("unauthorized", "/data/attributes/custom_price "));

        var listed = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.GetOrderAsync("1234", CancellationToken.None));
        var unlisted = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.GetOrderAsync("1234", CancellationToken.None));
        var changed = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.GetOrderAsync("1234", CancellationToken.None));

        Assert.Equal("Unauthorized", listed.Title);
        Assert.Contains("Unauthorized", listed.Message, StringComparison.Ordinal);
        Assert.Null(unlisted.Title);
        Assert.Null(unlisted.Pointer);
        Assert.Null(changed.Title);
        Assert.Null(changed.Pointer);
        var exceptions = new[] { listed, unlisted, changed }.Select(e => e.ToString());
        var everything = string.Join("\n", exceptions.Concat(rig.Logger.Entries.Select(e => e.Message)));
        Assert.DoesNotContain("Teapot", everything, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", everything, StringComparison.Ordinal);
        Assert.DoesNotContain("FREE-TEXT-DETAIL", everything, StringComparison.Ordinal);
        Assert.DoesNotContain(ApiClientRig.ApiKey, everything, StringComparison.Ordinal);
    }

    /// <summary>
    /// A call that is not answered in time is a timeout by the injected clock, with no inner exception.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Timeout_ASilentServer_IsRaisedWhenTheClockPassesThirtySeconds()
    {
        using var rig = new ApiClientRig();
        rig.Handler.Interrupt(HttpMethod.Get, OrderPath, FakeInterruptions.Silence);

        var call = rig.Client.GetOrderAsync("1234", CancellationToken.None);
        rig.Time.Advance(TimeSpan.FromSeconds(29));
        Assert.False(call.IsCompleted);
        rig.Time.Advance(TimeSpan.FromSeconds(1));
        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(() => call);

        Assert.Equal("Timeout", failure.Kind.ToString());
        Assert.Null(failure.InnerException);
        Assert.Null(failure.HttpStatus);
        Assert.Equal("Lemon Squeezy get order failed: Timeout.", failure.Message);
    }

    /// <summary>A cancellation the caller asked for stays a cancellation and is not turned into a timeout.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Cancellation_TheCallerCancels_StaysACancellation()
    {
        using var rig = new ApiClientRig();
        rig.Handler.Interrupt(HttpMethod.Get, OrderPath, FakeInterruptions.Silence);
        using var source = new CancellationTokenSource();

        var call = rig.Client.GetOrderAsync("1234", source.Token);
        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        Assert.Empty(rig.Logger.Warnings);
    }

    /// <summary>
    /// A broken connection, before or while the answer is read, is a transport failure that repeats nothing of the
    /// network error and carries no inner exception.
    /// </summary>
    /// <param name="broken">Whether the stream breaks instead of the connection.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Transport_ABrokenConnection_IsRaisedWithoutTheNetworkDetail(bool broken)
    {
        using var rig = new ApiClientRig();
        rig.Handler.Interrupt(
            HttpMethod.Get, OrderPath, broken ? FakeInterruptions.BrokenStream : FakeInterruptions.Transport);

        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.GetOrderAsync("1234", CancellationToken.None));

        Assert.Equal("Transport", failure.Kind.ToString());
        Assert.Null(failure.InnerException);
        Assert.DoesNotContain(FakeInterruptions.ConnectionDetail, failure.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(
            rig.Logger.Entries, e => e.Message.Contains(FakeInterruptions.ConnectionDetail, StringComparison.Ordinal));
    }

    /// <summary>
    /// An answer that announces more than the cap is refused from its headers: the body is never read, for a success
    /// and for a failure alike.
    /// </summary>
    /// <param name="status">The HTTP status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task TooLarge_AnAnnouncedBodyAboveTheCap_IsRefusedWithoutReadingIt(HttpStatusCode status)
    {
        using var rig = new ApiClientRig();
        var body = new OversizedContent(LemonSqueezyApiClient.MaxResponseBytes + 1L);
        rig.Handler.ReplyWith(HttpMethod.Get, OrderPath, new FakeReply(status, string.Empty, Content: body));

        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.GetOrderAsync("1234", CancellationToken.None));

        Assert.Equal("TooLarge", failure.Kind.ToString());
        Assert.Equal(status, failure.HttpStatus);
    }

    /// <summary>
    /// The host of 3.7.0 or later does not follow redirects, so a redirect answer reaches the client as it is: it is an
    /// unexpected status, and the client sends no second request to the address the answer names.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Redirect_AnAnswerThatNamesAnotherAddress_IsAnUnexpectedStatusAndIsNotFollowed()
    {
        using var rig = new ApiClientRig();
        rig.Handler.Reply(HttpMethod.Get, OrderPath, HttpStatusCode.Found, string.Empty);

        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.GetOrderAsync("1234", CancellationToken.None));

        Assert.Equal("UnexpectedStatus", failure.Kind.ToString());
        Assert.Equal(HttpStatusCode.Found, failure.HttpStatus);
        Assert.Single(rig.Handler.Requests);
    }

    /// <summary>
    /// The client the host gives the plugin keeps the redirect rule of the plugin contract, which the plugin relies on
    /// when it takes a 3xx answer for a failure.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Redirect_TheClientOfTheHost_ReturnsTheRedirectAnswerAsItIs()
    {
        await PluginHttpContract.AssertRedirectIsNotFollowedAsync(
            () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }));
    }

    /// <summary>
    /// An answer that came from another host, over clear text, or that does not say where it came from, is never read:
    /// it is raised as redirected away, whatever it holds.
    /// </summary>
    /// <param name="address">The address the answer says it came from, or <see langword="null"/> for none.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("https://evil.example/v1/orders/1234")]
    [InlineData("https://api.lemonsqueezy.com.evil.example/v1/orders/1234")]
    [InlineData("https://app.lemonsqueezy.com/v1/orders/1234")]
    [InlineData("http://api.lemonsqueezy.com/v1/orders/1234")]
    [InlineData(null)]
    public async Task RedirectedAway_AnAnswerFromAnotherAddress_IsNeverRead(string? address)
    {
        using var rig = new ApiClientRig();
        var reply = address is null
            ? new FakeReply(HttpStatusCode.OK, LemonSqueezySamples.Order(), KnowsItsRequest: false)
            : new FakeReply(HttpStatusCode.OK, LemonSqueezySamples.Order(), FinalUri: new Uri(address));
        rig.Handler.ReplyWith(HttpMethod.Get, OrderPath, reply);

        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.GetOrderAsync("1234", CancellationToken.None));

        Assert.Equal("RedirectedAway", failure.Kind.ToString());
        Assert.Contains("not called", Assert.Single(rig.Logger.Warnings), StringComparison.Ordinal);
    }

    /// <summary>
    /// A success answer that is not the document the call promises is unreadable: not JSON, not an object, no data, the
    /// names in another case, the wrong type, or no attributes.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"data\":null}")]
    [InlineData("{\"data\":[]}")]
    [InlineData("{\"DATA\":{\"type\":\"orders\",\"id\":\"1234\",\"attributes\":{}}}")]
    [InlineData("{\"data\":{\"type\":\"checkouts\",\"id\":\"1234\",\"attributes\":{}}}")]
    [InlineData("{\"data\":{\"type\":\"orders\",\"id\":\"1234\"}}")]
    public async Task Unreadable_AnAnswerThatIsNotTheDocumentPromised_IsRaised(string body)
    {
        using var rig = new ApiClientRig();
        rig.Handler.Reply(HttpMethod.Get, OrderPath, HttpStatusCode.OK, body);

        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.GetOrderAsync("1234", CancellationToken.None));

        Assert.Equal("Unreadable", failure.Kind.ToString());
        Assert.Null(failure.InnerException);
    }

    /// <summary>The refund request is the documented JSON:API body, sent as JSON:API.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundOrderAsync_TheRequest_IsTheDocumentedBody()
    {
        using var rig = new ApiClientRig();
        rig.Handler.Reply(
            HttpMethod.Post, OrderPath + "/refund", HttpStatusCode.OK, LemonSqueezySamples.Order(refunded: "100"));

        var order = await rig.Client.RefundOrderAsync("1234", 100, CancellationToken.None);

        var request = Assert.Single(rig.Handler.Requests);
        Assert.Equal(
            "{\"data\":{\"type\":\"orders\",\"id\":\"1234\",\"attributes\":{\"amount\":100}}}", request.Body);
        Assert.Equal("application/vnd.api+json", request.Headers["Content-Type"]);
        Assert.Equal(100, order.RefundedMinor);
    }

    /// <summary>A key that is blank is refused when the client is built, so no call is ever made with it.</summary>
    [Fact]
    public void Constructor_ABlankKey_IsRefused()
    {
        using var http = new HttpClient(new FakeHttpMessageHandler());

        Assert.Throws<ArgumentException>(
            () => new LemonSqueezyApiClient(
                http, " ", new RecordingLogger<LemonSqueezyApiClient>(), new PluginHttp(TimeProvider.System)));
    }

    /// <summary>A store and a variant are read from their own paths with the key, and carry the id and currency.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStoreAsyncAndGetVariantAsync_TheAnswers_AreReadMemberByMember()
    {
        using var rig = new ApiClientRig();
        rig.Handler.Reply(HttpMethod.Get, "/v1/stores/77", HttpStatusCode.OK, LemonSqueezySamples.Store());
        rig.Handler.Reply(HttpMethod.Get, "/v1/variants/88", HttpStatusCode.OK, LemonSqueezySamples.Variant());

        var store = await rig.Client.GetStoreAsync("77", CancellationToken.None);
        var variant = await rig.Client.GetVariantAsync("88", CancellationToken.None);

        Assert.Equal(new LemonSqueezyStore("77", "USD"), store);
        Assert.Equal(new LemonSqueezyVariant("88"), variant);
        Assert.All(rig.Handler.Requests, r => Assert.Equal("Bearer " + ApiClientRig.ApiKey, r.Headers["Authorization"]));
    }

    /// <summary>A store or a variant Lemon Squeezy does not know is no resource, and a wrong resource type is unreadable.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStoreAsyncAndGetVariantAsync_MissingOrWrongType_IsNullOrUnreadable()
    {
        using var rig = new ApiClientRig();
        rig.Handler.Reply(HttpMethod.Get, "/v1/stores/77", HttpStatusCode.NotFound, LemonSqueezySamples.Error("Not Found"));
        rig.Handler.Reply(
            HttpMethod.Get, "/v1/variants/88", HttpStatusCode.OK, LemonSqueezySamples.Store().Replace("stores", "orders"));

        Assert.Null(await rig.Client.GetStoreAsync("77", CancellationToken.None));
        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => rig.Client.GetVariantAsync("88", CancellationToken.None));

        Assert.Equal("Unreadable", failure.Kind.ToString());
    }
}
