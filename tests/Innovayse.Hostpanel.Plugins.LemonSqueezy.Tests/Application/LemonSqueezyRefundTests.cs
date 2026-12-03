using System.Globalization;
using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;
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

    /// <summary>The store key of the journal of the sample order's refund.</summary>
    private static readonly string JournalKey = LemonSqueezyRefundJournals.Key(LemonSqueezySamples.OrderId);

    /// <summary>Builds the instruction of a refund of the sample payment.</summary>
    /// <param name="amountMinor">The amount to refund in cents.</param>
    /// <param name="alreadyRefundedMinor">What the host has refunded already.</param>
    /// <param name="refundId">The host refund id.</param>
    /// <param name="gatewayOrderId">The gateway order id, the checkout id.</param>
    /// <param name="transactionId">The order id the host recorded when it settled the payment, or null.</param>
    /// <returns>The instruction.</returns>
    private static RefundInstruction Instruction(
        long amountMinor = 500,
        long alreadyRefundedMinor = 0,
        string refundId = "refund-0001",
        string gatewayOrderId = LemonSqueezySamples.CheckoutId,
        string? transactionId = null)
    {
        return new RefundInstruction(gatewayOrderId, amountMinor, refundId, alreadyRefundedMinor)
        {
            TransactionId = transactionId,
        };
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
            await harness.Store.SetAsync(
                OrderKey, LemonSqueezySamples.OrderId, LemonSqueezyOrderStore.OrderRetention, CancellationToken.None);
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
    /// A refund the order already shows, though this plugin has no record of sending it, is taken as made: it answers
    /// the same reference, sends nothing and logs a warning, because the reference is then no proof that the plugin
    /// refunded anything (a refund in the Lemon Squeezy dashboard raises the total too).
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ARepeatOfARefundThatHappened_SendsNothingAndAnswersTheSameReference()
    {
        using var harness = await PreparedAsync(order: LemonSqueezySamples.Order(refunded: "500"));

        var reference = await harness.Gateway.RefundAsync(Instruction(), CancellationToken.None);

        Assert.Equal("lsq-refund-1234-500", reference);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
        var warning = Assert.Single(harness.Logger.Warnings);
        Assert.Contains("no record of sending it", warning, StringComparison.Ordinal);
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
        Assert.Empty(harness.Logger.Warnings);
        Assert.Contains(
            harness.Logger.Entries,
            e => e.Level == LogLevel.Information && e.Message.Contains("repeat", StringComparison.Ordinal));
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

    /// <summary>
    /// The last refund whose answer was lost is retried after the order became fully refunded and the webhook told so:
    /// the record of the order is kept, so the retry still answers the same reference and sends nothing.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_TheLastRefundWhoseAnswerWasLost_AnswersTheSameReferenceOnTheRetry()
    {
        using var harness = await PreparedAsync(refundInterruption: FakeInterruptions.Transport);
        harness.Handler.Reply(
            HttpMethod.Get,
            GatewayHarness.OrderPath,
            HttpStatusCode.OK,
            LemonSqueezySamples.Order(status: "\"refunded\"", refunded: "2500"));
        await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => harness.Gateway.RefundAsync(Instruction(2500), CancellationToken.None));
        var notice = LemonSqueezySamples.Webhook(eventName: "\"order_refunded\"", status: "\"refunded\"");
        await harness.Gateway.HandleAsync(LemonSqueezySamples.SignedDelivery(notice), CancellationToken.None);

        var reference = await harness.Gateway.RefundAsync(Instruction(2500), CancellationToken.None);

        Assert.Equal("lsq-refund-1234-2500", reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
        Assert.StartsWith(LemonSqueezySamples.OrderId, harness.Store.Values[OrderKey], StringComparison.Ordinal);
    }

    /// <summary>
    /// The refund id and the amount are written to the record of the order before the request goes out, and stay when
    /// the outcome is unknown, so a retry that still sees the old total sends nothing and is raised as unclear.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ARetryWhileTheOrderStillShowsTheOldTotal_SendsNothingAndIsUnclear()
    {
        var journalBeforeTheRequest = false;
        GatewayHarness? current = null;
        using var harness = await PreparedAsync(refundInterruption: async ct =>
        {
            journalBeforeTheRequest = current!.Store.Values.ContainsKey(JournalKey);
            await FakeInterruptions.Transport(ct);
        });
        current = harness;
        await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => harness.Gateway.RefundAsync(Instruction(), CancellationToken.None));

        var unclear = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.RefundAsync(Instruction(), CancellationToken.None));

        Assert.True(journalBeforeTheRequest);
        Assert.Equal("RefundOutcomeUnclear", unclear.Rejection.ToString());
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
        Assert.Contains(
            "not sent again",
            Assert.Single(harness.Logger.Warnings, w => w.Contains("refund-0001", StringComparison.Ordinal)),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// A refusal by Lemon Squeezy proves the refund was not made, so its journal is cleared and the retry sends it.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ARefusedRefund_ClearsTheJournalAndTheRetryIsSent()
    {
        using var harness = await PreparedAsync(
            refund: LemonSqueezySamples.Error("Unprocessable Entity", "/data/attributes/amount"),
            refundStatus: HttpStatusCode.UnprocessableEntity);
        harness.Handler.Reply(
            HttpMethod.Post, GatewayHarness.RefundPath, HttpStatusCode.OK, LemonSqueezySamples.Order(refunded: "500"));
        await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => harness.Gateway.RefundAsync(Instruction(), CancellationToken.None));
        var cleared = !harness.Store.Values.ContainsKey(JournalKey);

        var reference = await harness.Gateway.RefundAsync(Instruction(), CancellationToken.None);

        Assert.True(cleared);
        Assert.Equal("lsq-refund-1234-500", reference);
        Assert.Equal(2, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }

    /// <summary>
    /// A refund, a part refund or one that brings the refunded total up to the total of the order writes its journal
    /// with a time to live of thirty days and leaves the record of the order as the webhook wrote it.
    /// </summary>
    /// <param name="amountMinor">The amount refunded, in cents.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(2500)]
    [InlineData(500)]
    public async Task RefundAsync_TheJournal_IsKeptForThirtyDaysAndTheRecordIsLeftAlone(long amountMinor)
    {
        using var harness = await PreparedAsync(
            refund: LemonSqueezySamples.Order(refunded: amountMinor.ToString(CultureInfo.InvariantCulture)));

        var seeded = harness.Store.Operations.Count;

        await harness.Gateway.RefundAsync(Instruction(amountMinor), CancellationToken.None);

        Assert.Equal(PluginStoreLimits.MaxTimeToLive, harness.Store.Lifetimes[JournalKey]);
        Assert.Equal(LemonSqueezySamples.OrderId, harness.Store.Values[OrderKey]);
        Assert.Equal(LemonSqueezyOrderStore.OrderRetention, harness.Store.Lifetimes[OrderKey]);
        Assert.DoesNotContain(
            harness.Store.Operations.Skip(seeded), operation => operation.EndsWith(OrderKey, StringComparison.Ordinal));
    }

    /// <summary>
    /// A refund whose instruction names the order goes straight to that order and needs no record of the webhook; the
    /// checkout is read only to find a journal an earlier release may have left, and the amount is sent once.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AnInstructionThatNamesTheOrder_NeedsNoRecord()
    {
        using var harness = await PreparedAsync(recorded: false);

        var reference = await harness.Gateway.RefundAsync(
            Instruction(transactionId: LemonSqueezySamples.OrderId), CancellationToken.None);

        Assert.Equal("lsq-refund-1234-500", reference);
        Assert.Equal(
            new[]
            {
                "GET " + GatewayHarness.OrderPath,
                "GET " + GatewayHarness.CheckoutPath,
                "POST " + GatewayHarness.RefundPath,
            },
            harness.Handler.Requests.Select(r => r.Method + " " + r.Path).ToArray());
        Assert.False(harness.Store.Values.ContainsKey(OrderKey));
        Assert.Contains(JournalKey, harness.Store.Values.Keys);
    }

    /// <summary>
    /// The order the instruction names is still checked: an order that is not paid, or that belongs to another store,
    /// is never refunded.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AnInstructionThatNamesAnOrderThatMayNotBeRefunded_SendsNothing()
    {
        using var unpaid = await PreparedAsync(
            order: LemonSqueezySamples.Order(status: "\"pending\""), recorded: false);
        using var elsewhere = await PreparedAsync(order: LemonSqueezySamples.Order(storeId: "99"), recorded: false);

        var first = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => unpaid.Gateway.RefundAsync(
                Instruction(transactionId: LemonSqueezySamples.OrderId), CancellationToken.None));
        var second = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => elsewhere.Gateway.RefundAsync(
                Instruction(transactionId: LemonSqueezySamples.OrderId), CancellationToken.None));

        Assert.Equal("OrderNotPaid", first.Rejection.ToString());
        Assert.Equal("AnswerForAnotherResource", second.Rejection.ToString());
        Assert.Equal(0, unpaid.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
        Assert.Equal(0, elsewhere.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }

    /// <summary>
    /// A refund named by its order id looks for a journal an earlier release may have left, through the checkout. When
    /// the checkout is unknown or cannot be trusted, that journal cannot be ruled out, so the refund is refused as
    /// unclear and nothing is sent: only a confirmed absence lets it go.
    /// </summary>
    /// <param name="checkoutStatus">The HTTP status the checkout read answers with.</param>
    /// <param name="checkout">The body the checkout read answers with.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.NotFound, "unknown")]
    [InlineData(HttpStatusCode.OK, "mismatch")]
    public async Task RefundAsync_AnInstructionThatNamesTheOrderAndAnUnreadableCheckout_IsRefusedAsUnclear(
        HttpStatusCode checkoutStatus, string checkout)
    {
        using var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            GatewayHarness.CheckoutPath,
            checkoutStatus,
            checkout == "unknown"
                ? LemonSqueezySamples.Error("Not Found")
                : LemonSqueezySamples.Checkout(storeId: "99"));
        harness.Handler.Reply(HttpMethod.Get, GatewayHarness.OrderPath, HttpStatusCode.OK, LemonSqueezySamples.Order());
        harness.Handler.Reply(
            HttpMethod.Post, GatewayHarness.RefundPath, HttpStatusCode.OK, LemonSqueezySamples.Order(refunded: "500"));

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.RefundAsync(
                Instruction(transactionId: LemonSqueezySamples.OrderId), CancellationToken.None));

        Assert.Equal("RefundOutcomeUnclear", refusal.Rejection.ToString());
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
        Assert.DoesNotContain(JournalKey, harness.Store.Values.Keys);
    }

    /// <summary>
    /// A transaction id that is not an order id is not followed: the order is found through the checkout, as for a
    /// payment the host holds no order id for.
    /// </summary>
    /// <param name="transactionId">The text the host passed.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("../v1/orders/1234")]
    [InlineData("0123")]
    public async Task RefundAsync_AnInstructionWithoutAUsableOrderId_FindsTheOrderThroughTheCheckout(
        string? transactionId)
    {
        using var harness = await PreparedAsync();

        var reference = await harness.Gateway.RefundAsync(
            Instruction(transactionId: transactionId), CancellationToken.None);

        Assert.Equal("lsq-refund-1234-500", reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Get, GatewayHarness.CheckoutPath));
    }

    /// <summary>
    /// The retry of the last refund after the longest time the host's store keeps a value is still answered with the
    /// same reference and sends nothing when the instruction names the order, because the order itself shows the
    /// refund. Without the order id the record has expired, so the refund is refused rather than guessed.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ARetryAfterTheLongestTimeToLive_NeedsTheOrderIdAndSendsNothing()
    {
        using var harness = await PreparedAsync(refundInterruption: FakeInterruptions.Transport);
        harness.Handler.Reply(
            HttpMethod.Get,
            GatewayHarness.OrderPath,
            HttpStatusCode.OK,
            LemonSqueezySamples.Order(status: "\"refunded\"", refunded: "2500"));
        await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => harness.Gateway.RefundAsync(
                Instruction(2500, transactionId: LemonSqueezySamples.OrderId), CancellationToken.None));

        harness.Store.Elapse(PluginStoreLimits.MaxTimeToLive + TimeSpan.FromDays(1));
        var reference = await harness.Gateway.RefundAsync(
            Instruction(2500, transactionId: LemonSqueezySamples.OrderId), CancellationToken.None);
        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.RefundAsync(Instruction(2500), CancellationToken.None));

        Assert.Equal("lsq-refund-1234-2500", reference);
        Assert.Equal("OrderNotRecorded", refusal.Rejection.ToString());
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }

    /// <summary>
    /// The journal is kept under the order, so a webhook notice that arrives after a refund whose answer was lost
    /// does not clear it: the retry is still refused as unclear.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_TheJournalByOrder_SurvivesALaterWebhookNotice()
    {
        using var harness = await PreparedAsync(refundInterruption: FakeInterruptions.Transport);
        await Assert.ThrowsAsync<LemonSqueezyApiException>(
            () => harness.Gateway.RefundAsync(Instruction(), CancellationToken.None));
        var notice = LemonSqueezySamples.Webhook(eventName: "\"order_refunded\"", status: "\"partial_refund\"");
        await harness.Gateway.HandleAsync(LemonSqueezySamples.SignedDelivery(notice), CancellationToken.None);

        var unclear = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.RefundAsync(Instruction(), CancellationToken.None));

        Assert.Equal("RefundOutcomeUnclear", unclear.Rejection.ToString());
        Assert.Contains(JournalKey, harness.Store.Values.Keys);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }

    /// <summary>A store that cannot take the journal sends nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AStoreThatCannotTakeTheJournal_SendsNothing()
    {
        using var harness = await PreparedAsync();
        harness.Store.FailWrites = true;

        await Assert.ThrowsAsync<PluginStoreQuotaException>(
            () => harness.Gateway.RefundAsync(Instruction(), CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }

    /// <summary>One refund id used for two amounts is refused, whatever the order shows.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_OneRefundIdForTwoAmounts_IsRefused()
    {
        using var harness = await PreparedAsync();
        var journal = new LemonSqueezyRefundStart(LemonSqueezyRefundJournals.RefundKey("refund-0001"), 400, 400);
        await harness.Store.SetAsync(JournalKey, LemonSqueezyRefundJournals.Write(journal), CancellationToken.None);

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.RefundAsync(Instruction(), CancellationToken.None));

        Assert.Equal("RefundChanged", refusal.Rejection.ToString());
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }

    /// <summary>
    /// A new refund is refused as unclear while the record holds the journal of another refund id, and nothing is
    /// sent: that refund may have been made and not yet shown.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AJournalOfAnotherRefund_RefusesTheNewRefundAsUnclear()
    {
        using var harness = await PreparedAsync();
        var journal = new LemonSqueezyRefundStart(LemonSqueezyRefundJournals.RefundKey("refund-0001"), 400, 400);
        var held = LemonSqueezyRefundJournals.Write(journal);
        await harness.Store.SetAsync(JournalKey, held, CancellationToken.None);

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.RefundAsync(Instruction(refundId: "refund-0002"), CancellationToken.None));

        Assert.Equal("RefundOutcomeUnclear", refusal.Rejection.ToString());
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
        Assert.Equal(held, harness.Store.Values[JournalKey]);
    }

    /// <summary>
    /// A journal of another refund that the order already shows is history: the next refund is sent, and the journal
    /// is replaced by its own.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AJournalOfAnotherRefundTheOrderShows_DoesNotBlockTheNextRefund()
    {
        using var harness = await PreparedAsync(
            order: LemonSqueezySamples.Order(status: "\"partial_refund\"", refunded: "500"),
            refund: LemonSqueezySamples.Order(status: "\"partial_refund\"", refunded: "800"));
        var journal = new LemonSqueezyRefundStart(LemonSqueezyRefundJournals.RefundKey("refund-0001"), 500, 500);
        await harness.Store.SetAsync(JournalKey, LemonSqueezyRefundJournals.Write(journal), CancellationToken.None);

        var reference = await harness.Gateway.RefundAsync(
            Instruction(amountMinor: 300, alreadyRefundedMinor: 500, refundId: "refund-0002"), CancellationToken.None);

        Assert.Equal("lsq-refund-1234-800", reference);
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
    /// The overload without the amount already refunded is not supported, since a repeat could not be told. The plugin
    /// does not implement it, so the contract's default body refuses it.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_TheOverloadWithoutTheRefundedTotal_IsNotSupported()
    {
        using var harness = new GatewayHarness();
        IPaymentPlugin plugin = harness.Gateway;

        await Assert.ThrowsAsync<NotSupportedException>(
            () => plugin.RefundAsync(LemonSqueezySamples.CheckoutId, 500, CancellationToken.None));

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

    /// <summary>
    /// A refund that was in flight under an earlier release has its journal inside the old order record. After the
    /// upgrade the retry honours it like the new journal: while the order does not show the refund it is raised as
    /// unclear, and once the order shows it the earlier reference is answered. Nothing is sent either way, whether or
    /// not the instruction names the order.
    /// </summary>
    /// <param name="namesTheOrder">Whether the instruction carries the order id.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefundAsync_ARefundInFlightUnderAnEarlierRelease_IsNotSentAgain(bool namesTheOrder)
    {
        var key = LemonSqueezyRefundJournals.RefundKey("refund-0001");
        var legacy = LemonSqueezySamples.OrderId + ";" + key + ";500;500";
        using var unshown = await PreparedAsync();
        await unshown.Store.SetAsync(OrderKey, legacy, CancellationToken.None);
        using var shown = await PreparedAsync(order: LemonSqueezySamples.Order(refunded: "500"));
        await shown.Store.SetAsync(OrderKey, legacy, CancellationToken.None);
        var transactionId = namesTheOrder ? LemonSqueezySamples.OrderId : null;

        var unclear = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => unshown.Gateway.RefundAsync(Instruction(transactionId: transactionId), CancellationToken.None));
        var reference = await shown.Gateway.RefundAsync(
            Instruction(transactionId: transactionId), CancellationToken.None);

        Assert.Equal("RefundOutcomeUnclear", unclear.Rejection.ToString());
        Assert.Equal("lsq-refund-1234-500", reference);
        Assert.Equal(0, unshown.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
        Assert.Equal(0, shown.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
        Assert.Equal(legacy, unshown.Store.Values[OrderKey]);
        Assert.DoesNotContain(
            shown.Logger.Warnings, w => w.Contains("no record of sending", StringComparison.Ordinal));
    }

    /// <summary>A refund the host states in another currency than the store charges in is refused before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AnotherCurrencyThanTheStore_IsRefusedBeforeAnyCall()
    {
        using var harness = await PreparedAsync();

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.RefundAsync(Instruction() with { Currency = "978" }, CancellationToken.None));

        Assert.Equal("UnsupportedCurrency", refusal.Rejection.ToString());
        Assert.Empty(harness.Handler.Requests);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, GatewayHarness.RefundPath));
    }
}
