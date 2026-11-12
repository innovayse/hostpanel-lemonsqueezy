using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Application;

/// <summary>
/// Refunds: money moves only for a paid order read from the API, a repeat is told from a new refund by the refunded
/// total and never sent twice, and the reference is the one a retry repeats.
/// </summary>
public sealed class LemonSqueezyRefundTests
{
    /// <summary>The store key the webhook records the sample order under.</summary>
    private static readonly string OrderKey = LemonSqueezyOrderLink.StoreKey(LemonSqueezySamples.OrderNumber);

    /// <summary>Builds the instruction of a refund of the sample payment.</summary>
    /// <param name="amountMinor">The amount to refund in cents.</param>
    /// <param name="alreadyRefundedMinor">What the host has refunded already.</param>
    /// <param name="refundId">The host refund id.</param>
    /// <param name="gatewayOrderId">The gateway order id, the checkout id.</param>
    /// <returns>The instruction.</returns>
    private static RefundInstruction Instruction(
        long amountMinor = 500,
        long alreadyRefundedMinor = 0,
        string refundId = "refund-0001",
        string gatewayOrderId = LemonSqueezySamples.CheckoutId)
    {
        return new RefundInstruction(gatewayOrderId, amountMinor, refundId, alreadyRefundedMinor);
    }

    /// <summary>Sets up a harness whose Lemon Squeezy answers a checkout, an order and a refund.</summary>
    /// <param name="order">
    /// The order the read answers, or <see langword="null"/> for a paid one with nothing refunded.
    /// </param>
    /// <param name="refund">The answer of the refund call, or <see langword="null"/> for one that refunded 500.</param>
    /// <param name="recorded">Whether the webhook recorded the order of the checkout.</param>
    /// <param name="orderStatus">The HTTP status the order read answers with.</param>
    /// <param name="refundStatus">The HTTP status the refund call answers with.</param>
    /// <param name="refundInterruption">
    /// What happens to the refund request instead of an answer, or <see langword="null"/> to answer it.
    /// </param>
    /// <returns>The harness.</returns>
    private static async Task<GatewayHarness> PreparedAsync(
        string? order = null,
        string? refund = null,
        bool recorded = true,
        HttpStatusCode orderStatus = HttpStatusCode.OK,
        HttpStatusCode refundStatus = HttpStatusCode.OK,
        Func<CancellationToken, Task>? refundInterruption = null)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, GatewayHarness.CheckoutPath, HttpStatusCode.OK, LemonSqueezySamples.Checkout());
        harness.Handler.Reply(
            HttpMethod.Get, GatewayHarness.OrderPath, orderStatus, order ?? LemonSqueezySamples.Order());
        if (refundInterruption is null)
        {
            harness.Handler.Reply(
                HttpMethod.Post,
                GatewayHarness.RefundPath,
                refundStatus,
                refund ?? LemonSqueezySamples.Order(refunded: "500"));
        }
        else
        {
            harness.Handler.Interrupt(HttpMethod.Post, GatewayHarness.RefundPath, refundInterruption);
        }

        if (recorded)
        {
            await harness.Store.SetAsync(OrderKey, LemonSqueezySamples.OrderId, CancellationToken.None);
        }

        return harness;
    }

    /// <summary>
    /// A refund of a paid order reads the checkout and the order, sends the amount once, and answers a reference made
    /// from the order and the total refunded afterwards.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_APaidOrder_SendsTheAmountOnceAndAnswersTheReference()
    {
        using var harness = await PreparedAsync();

        var reference = await harness.Gateway.RefundAsync(Instruction(), CancellationToken.None);

        Assert.Equal("lsq-refund-1234-500", reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
        var sent = harness.Handler.Requests.Single(r => r.Method == HttpMethod.Post);
        using var body = JsonDocument.Parse(sent.Body);
        var data = body.RootElement.GetProperty("data");
        Assert.Equal("orders", data.GetProperty("type").GetString());
        Assert.Equal("1234", data.GetProperty("id").GetString());
        Assert.Equal(500, data.GetProperty("attributes").GetProperty("amount").GetInt64());
        Assert.Equal("Bearer " + GatewayHarness.TestApiKey, sent.Headers["Authorization"]);
        Assert.Equal("application/vnd.api+json", sent.Headers["Content-Type"]);
        var sequence = harness.Handler.Requests.Select(r => r.Method + " " + r.Path).ToArray();
        Assert.Equal(
            new[]
            {
                "GET " + GatewayHarness.CheckoutPath,
                "GET " + GatewayHarness.OrderPath,
                "POST " + GatewayHarness.RefundPath,
            },
            sequence);
    }

    /// <summary>
    /// A second partial refund sends only its own amount, and its reference counts what the host had refunded before.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ASecondPartialRefund_SendsOnlyItsOwnAmount()
    {
        using var harness = await PreparedAsync(
            order: LemonSqueezySamples.Order(status: "\"partial_refund\"", refunded: "500"),
            refund: LemonSqueezySamples.Order(status: "\"partial_refund\"", refunded: "800"));

        var reference = await harness.Gateway.RefundAsync(
            Instruction(amountMinor: 300, alreadyRefundedMinor: 500, refundId: "refund-0002"), CancellationToken.None);

        Assert.Equal("lsq-refund-1234-800", reference);
        using var body = JsonDocument.Parse(harness.Handler.Requests.Single(r => r.Method == HttpMethod.Post).Body);
        Assert.Equal(
            300, body.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("amount").GetInt64());
    }

    /// <summary>
    /// A repeat of a refund that happened, whether the first call timed out or the host crashed, is recognised by the
    /// refunded total, answers the same reference and sends nothing.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ARepeatOfARefundThatHappened_SendsNothingAndAnswersTheSameReference()
    {
        using var harness = await PreparedAsync(order: LemonSqueezySamples.Order(refunded: "500"));

        var reference = await harness.Gateway.RefundAsync(Instruction(), CancellationToken.None);

        Assert.Equal("lsq-refund-1234-500", reference);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
        var information = Assert.Single(harness.Logger.Entries, e => e.Level == LogLevel.Information);
        Assert.Contains("repeat", information.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The same refund asked twice is sent once: the first call sends it, and the second finds it in the refunded
    /// total.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_TheSameRefundTwice_IsSentOnce()
    {
        using var harness = await PreparedAsync();
        harness.Handler.Reply(
            HttpMethod.Get, GatewayHarness.OrderPath, HttpStatusCode.OK, LemonSqueezySamples.Order(refunded: "500"));

        var first = await harness.Gateway.RefundAsync(Instruction(), CancellationToken.None);
        var second = await harness.Gateway.RefundAsync(Instruction(), CancellationToken.None);

        Assert.Equal(first, second);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }

    /// <summary>
    /// A refund request that failed after it was made is raised, and the retry finds it in the refunded total instead
    /// of sending again.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ARequestThatFailedAfterItWasMade_IsFoundByTheRetry()
    {
        using var harness = await PreparedAsync(refundInterruption: FakeInterruptions.Transport);
        harness.Handler.Reply(
            HttpMethod.Get, GatewayHarness.OrderPath, HttpStatusCode.OK, LemonSqueezySamples.Order(refunded: "500"));

        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => harness.Gateway.RefundAsync(Instruction(), CancellationToken.None));
        var reference = await harness.Gateway.RefundAsync(Instruction(), CancellationToken.None);

        Assert.Equal("Transport", failure.Kind.ToString());
        Assert.Equal("lsq-refund-1234-500", reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }

    /// <summary>A refund that times out is raised by the injected clock, never reported as done.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ARequestThatTimesOut_IsRaisedAndNotReportedAsDone()
    {
        using var harness = await PreparedAsync(refundInterruption: FakeInterruptions.Silence);

        var call = harness.Gateway.RefundAsync(Instruction(), CancellationToken.None);
        harness.Time.Advance(TimeSpan.FromSeconds(31));
        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(() => call);

        Assert.Equal("Timeout", failure.Kind.ToString());
        Assert.Null(failure.InnerException);
    }

    /// <summary>
    /// An order that is not paid, not of the mode or the store, in another currency or without readable amounts is
    /// never refunded, and nothing is sent.
    /// </summary>
    /// <param name="member">The member of the order that is wrong.</param>
    /// <param name="fragment">The raw JSON fragment it carries.</param>
    /// <param name="rejection">The name of the refusal.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("status", "\"pending\"", "OrderNotPaid")]
    [InlineData("status", "\"failed\"", "OrderNotPaid")]
    [InlineData("status", "\"fraudulent\"", "OrderNotPaid")]
    [InlineData("status", "\"Paid\"", "OrderNotPaid")]
    [InlineData("status", "null", "OrderNotPaid")]
    [InlineData("currency", "\"EUR\"", "UnsupportedCurrency")]
    [InlineData("currency", "null", "UnsupportedCurrency")]
    [InlineData("testMode", "false", "AnswerForAnotherResource")]
    [InlineData("testMode", "null", "AnswerForAnotherResource")]
    [InlineData("storeId", "99", "AnswerForAnotherResource")]
    [InlineData("id", "\"5678\"", "AnswerForAnotherResource")]
    [InlineData("total", "0", "AmountUnreadable")]
    [InlineData("total", "2500.5", "AmountUnreadable")]
    [InlineData("total", "null", "AmountUnreadable")]
    [InlineData("refunded", "null", "AmountUnreadable")]
    [InlineData("refunded", "-1", "AmountUnreadable")]
    [InlineData("refunded", "\"0\"", "AmountUnreadable")]
    [InlineData("refunded", "2147483648", "AmountUnreadable")]
    public async Task RefundAsync_AnOrderThatMayNotBeRefunded_SendsNothing(
        string member, string fragment, string rejection)
    {
        using var harness = await PreparedAsync(order: member switch
        {
            "status" => LemonSqueezySamples.Order(status: fragment),
            "currency" => LemonSqueezySamples.Order(currency: fragment),
            "testMode" => LemonSqueezySamples.Order(testMode: fragment),
            "storeId" => LemonSqueezySamples.Order(storeId: fragment),
            "id" => LemonSqueezySamples.Order(id: fragment),
            "total" => LemonSqueezySamples.Order(total: fragment),
            "refunded" => LemonSqueezySamples.Order(refunded: fragment),
            _ => throw new ArgumentOutOfRangeException(nameof(member)),
        });

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.RefundAsync(Instruction(), CancellationToken.None));

        Assert.Equal(rejection, refusal.Rejection.ToString());
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }

    /// <summary>
    /// A refund beyond what the order was paid for is refused before anything is sent: more than the total, more than
    /// what is left after a refund made elsewhere, or together with what the host refunded more than the total.
    /// </summary>
    /// <param name="amount">The amount to refund.</param>
    /// <param name="already">What the host has refunded already.</param>
    /// <param name="refunded">The refunded amount of the order.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(2501L, 0L, "0")]
    [InlineData(600L, 2000L, "2000")]
    [InlineData(2000L, 1000L, "1000")]
    [InlineData(1600L, 0L, "1000")]
    public async Task RefundAsync_ARefundBeyondTheOrder_IsRefusedBeforeAnythingIsSent(
        long amount, long already, string refunded)
    {
        using var harness = await PreparedAsync(order: LemonSqueezySamples.Order(refunded: refunded));

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.RefundAsync(Instruction(amount, already), CancellationToken.None));

        Assert.Equal("RefundExceedsOrder", refusal.Rejection.ToString());
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }

    /// <summary>
    /// A refund made in the Lemon Squeezy dashboard raises the refunded total, so a host refund the total already
    /// covers looks like a repeat: it is not sent, and the administrator reconciles it by hand. It is never paid twice.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ARefundTheDashboardTotalAlreadyCovers_LooksLikeARepeatAndIsNotSent()
    {
        using var harness = await PreparedAsync(order: LemonSqueezySamples.Order(refunded: "2000"));

        var reference = await harness.Gateway.RefundAsync(Instruction(600, 0), CancellationToken.None);

        Assert.Equal("lsq-refund-1234-600", reference);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }

    /// <summary>
    /// A fully refunded order is still recognised for the repeat of the refund that emptied it, and refuses a new one.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AFullyRefundedOrder_AnswersTheRepeatAndRefusesANewRefund()
    {
        using var harness = await PreparedAsync(
            order: LemonSqueezySamples.Order(status: "\"refunded\"", refunded: "2500"));

        var repeat = await harness.Gateway.RefundAsync(Instruction(2500, 0), CancellationToken.None);
        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.RefundAsync(Instruction(100, 2500, "refund-0003"), CancellationToken.None));

        Assert.Equal("lsq-refund-1234-2500", repeat);
        Assert.Equal("RefundExceedsOrder", refusal.Rejection.ToString());
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }

    /// <summary>When the answer does not confirm the refund it is raised, not reported as done.</summary>
    /// <param name="refund">The answer of the refund call.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(
        "{\"data\":{\"type\":\"orders\",\"id\":\"1234\","
        + "\"attributes\":{\"store_id\":77,\"refunded_amount\":0}}}")]
    [InlineData("{\"data\":{\"type\":\"orders\",\"id\":\"1234\",\"attributes\":{\"store_id\":77}}}")]
    [InlineData(
        "{\"data\":{\"type\":\"orders\",\"id\":\"5678\","
        + "\"attributes\":{\"store_id\":77,\"refunded_amount\":500}}}")]
    public async Task RefundAsync_AnAnswerThatDoesNotConfirmTheRefund_IsRaised(string refund)
    {
        using var harness = await PreparedAsync(refund: refund);

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.RefundAsync(Instruction(), CancellationToken.None));

        Assert.Equal("RefundNotConfirmed", refusal.Rejection.ToString());
        Assert.Contains("did not confirm", Assert.Single(harness.Logger.Warnings), StringComparison.Ordinal);
    }

    /// <summary>A refusal of the refund by Lemon Squeezy is raised with its status and nothing of its text.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ARefusalOfTheRefund_IsRaisedWithoutFreeText()
    {
        using var harness = await PreparedAsync(
            refund: LemonSqueezySamples.Error("Unprocessable Entity", "/data/attributes/amount"),
            refundStatus: HttpStatusCode.UnprocessableEntity);

        var failure = await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => harness.Gateway.RefundAsync(Instruction(), CancellationToken.None));

        Assert.Equal("Refused", failure.Kind.ToString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, failure.HttpStatus);
        Assert.Contains("/data/attributes/amount", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("FREE-TEXT-DETAIL", failure.ToString(), StringComparison.Ordinal);
        Assert.Null(failure.InnerException);
    }

    /// <summary>
    /// An order the webhook has not recorded, a checkout or an order Lemon Squeezy does not know, or a checkout that is
    /// not followed, is refused before anything is sent.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_NothingToRefund_IsRefusedBeforeAnythingIsSent()
    {
        using var notRecorded = await PreparedAsync(recorded: false);
        var first = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => notRecorded.Gateway.RefundAsync(Instruction(), CancellationToken.None));

        using var unknownCheckout = new GatewayHarness();
        var notFound = LemonSqueezySamples.Error("Not Found");
        unknownCheckout.Handler.Reply(HttpMethod.Get, GatewayHarness.CheckoutPath, HttpStatusCode.NotFound, notFound);
        var second = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => unknownCheckout.Gateway.RefundAsync(Instruction(), CancellationToken.None));

        using var unknownOrder = await PreparedAsync(
            order: LemonSqueezySamples.Error("Not Found"), orderStatus: HttpStatusCode.NotFound);
        var third = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => unknownOrder.Gateway.RefundAsync(Instruction(), CancellationToken.None));

        using var otherStore = new GatewayHarness();
        var elsewhere = LemonSqueezySamples.Checkout(storeId: "99");
        otherStore.Handler.Reply(HttpMethod.Get, GatewayHarness.CheckoutPath, HttpStatusCode.OK, elsewhere);
        var fourth = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => otherStore.Gateway.RefundAsync(Instruction(), CancellationToken.None));

        Assert.Equal("OrderNotRecorded", first.Rejection.ToString());
        Assert.Equal("CheckoutUnknown", second.Rejection.ToString());
        Assert.Equal("OrderUnknown", third.Rejection.ToString());
        Assert.Equal("AnswerForAnotherResource", fourth.Rejection.ToString());
        Assert.Equal(0, notRecorded.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
        Assert.Equal(0, unknownCheckout.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
        Assert.Equal(0, unknownOrder.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
        Assert.Equal(0, otherStore.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }

    /// <summary>An id that is not a checkout id is refused without asking Lemon Squeezy anything.</summary>
    /// <param name="id">The id.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("1234")]
    [InlineData("../v1/orders/1234")]
    public async Task RefundAsync_AnIdThatIsNotACheckoutId_IsRefusedWithoutACall(string id)
    {
        using var harness = new GatewayHarness();

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.RefundAsync(Instruction(gatewayOrderId: id), CancellationToken.None));

        Assert.Equal("CheckoutUnknown", refusal.Rejection.ToString());
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>Values that cannot describe a refund are refused before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ValuesThatCannotDescribeARefund_AreRefusedBeforeAnyCall()
    {
        using var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => harness.Gateway.RefundAsync(null!, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.RefundAsync(Instruction(gatewayOrderId: " "), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.RefundAsync(Instruction(amountMinor: 0), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.RefundAsync(Instruction(amountMinor: -5), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.RefundAsync(Instruction(amountMinor: 2147483648L), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.RefundAsync(Instruction(alreadyRefundedMinor: -1), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.RefundAsync(Instruction(alreadyRefundedMinor: 2147483648L), CancellationToken.None));
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// The overload without the amount already refunded is not supported, since a repeat could not be told.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_TheOverloadWithoutTheRefundedTotal_IsNotSupported()
    {
        using var harness = new GatewayHarness();

        await Assert.ThrowsAsync<NotSupportedException>(
            () => harness.Gateway.RefundAsync(LemonSqueezySamples.CheckoutId, 500, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>The key and the secret never appear in a log line or an exception of a refund.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_Logging_NeverCarriesTheKeyOrTheSecret()
    {
        using var harness = await PreparedAsync();

        await harness.Gateway.RefundAsync(Instruction(), CancellationToken.None);

        Assert.NotEmpty(harness.Logger.Entries);
        Assert.DoesNotContain(
            harness.Logger.Entries,
            e => e.Message.Contains(GatewayHarness.TestApiKey, StringComparison.Ordinal)
                || e.Message.Contains(LemonSqueezySamples.WebhookSecret, StringComparison.Ordinal));
    }
}
