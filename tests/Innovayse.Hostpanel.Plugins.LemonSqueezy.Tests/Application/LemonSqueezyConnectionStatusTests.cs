using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Lifecycle;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Application;

/// <summary>
/// The status the admin Test Connection button reads: real authenticated reads of the store and the variant, so a wrong
/// key, store, variant or currency never shows healthy, and a plugin store that nears the host's cap shows degraded.
/// </summary>
public sealed class LemonSqueezyConnectionStatusTests
{
    /// <summary>The path of the store read.</summary>
    private const string StorePath = "/v1/stores/77";

    /// <summary>The path of the variant read.</summary>
    private const string VariantPath = "/v1/variants/88";

    /// <summary>Sets up a harness whose Lemon Squeezy answers the store and the variant.</summary>
    /// <param name="store">The store answer, or <see langword="null"/> for a good one.</param>
    /// <param name="variant">The variant answer, or <see langword="null"/> for a good one.</param>
    /// <param name="storeStatus">The HTTP status of the store read.</param>
    /// <param name="variantStatus">The HTTP status of the variant read.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness Prepared(
        string? store = null,
        string? variant = null,
        HttpStatusCode storeStatus = HttpStatusCode.OK,
        HttpStatusCode variantStatus = HttpStatusCode.OK)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, StorePath, storeStatus, store ?? LemonSqueezySamples.Store());
        harness.Handler.Reply(HttpMethod.Get, VariantPath, variantStatus, variant ?? LemonSqueezySamples.Variant());
        return harness;
    }

    /// <summary>Asks the gateway for its connection status.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The report.</returns>
    private static Task<PluginStatusReport> ReportAsync(GatewayHarness harness)
    {
        return ((IPluginStatus)harness.Gateway).GetStatusAsync(CancellationToken.None);
    }

    /// <summary>Fills the plugin store with order keys, as paid orders would.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="count">How many keys to write.</param>
    /// <returns>A task that completes when the keys are written.</returns>
    private static async Task FillAsync(GatewayHarness harness, int count)
    {
        for (var i = 0; i < count; i++)
        {
            await harness.Store.SetAsync(LemonSqueezyOrderLink.StoreKey("INV-" + i), "1", CancellationToken.None);
        }
    }

    /// <summary>A key, store and variant Lemon Squeezy accepts are healthy, and the calls carry the key to the API.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AnAcceptedKeyStoreAndVariant_IsHealthy()
    {
        using var harness = Prepared();

        var report = await ReportAsync(harness);

        Assert.Equal(PluginHealth.Healthy, report.Health);
        Assert.Equal(2, harness.Handler.Requests.Count);
        Assert.All(harness.Handler.Requests, r => Assert.Equal("Bearer " + GatewayHarness.TestApiKey, r.Headers["Authorization"]));
        Assert.All(harness.Handler.Requests, r => Assert.Equal("api.lemonsqueezy.com", r.Host));
        Assert.DoesNotContain(GatewayHarness.TestApiKey, report.Detail, StringComparison.Ordinal);
        Assert.Contains("0 of the 1000 keys", report.Detail, StringComparison.Ordinal);
    }

    /// <summary>A refused key or an outage is unavailable, and the detail carries no key and no Lemon Squeezy text.</summary>
    /// <param name="httpStatus">The status Lemon Squeezy answers.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(503)]
    public async Task GetStatusAsync_AFailedRead_IsUnavailableWithoutAKeyOrVendorText(int httpStatus)
    {
        using var harness = Prepared(store: LemonSqueezySamples.Error("Unauthenticated"), storeStatus: (HttpStatusCode)httpStatus);

        var report = await ReportAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.Contains("could not be asked", report.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, report.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("FREE-TEXT-DETAIL", report.Detail, StringComparison.Ordinal);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, VariantPath));
    }

    /// <summary>A store Lemon Squeezy does not know, or answers as another store, is unavailable and the variant is not read.</summary>
    /// <param name="notFound">Whether the store read answers 404 (otherwise it answers another id).</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetStatusAsync_AnUnknownStore_IsUnavailable(bool notFound)
    {
        using var harness = notFound
            ? Prepared(store: LemonSqueezySamples.Error("Not Found"), storeStatus: HttpStatusCode.NotFound)
            : Prepared(store: LemonSqueezySamples.Store(id: "\"99\""));

        var report = await ReportAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.Contains("does not know the store", report.Detail, StringComparison.Ordinal);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, VariantPath));
    }

    /// <summary>A store that charges in another currency than the setting is unavailable, because no order would count as paid.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AStoreInAnotherCurrency_IsUnavailable()
    {
        using var harness = Prepared(store: LemonSqueezySamples.Store(currency: "\"EUR\""));

        var report = await ReportAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.Contains("currency", report.Detail, StringComparison.Ordinal);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, VariantPath));
    }

    /// <summary>A variant Lemon Squeezy does not know, or answers as another variant, is unavailable.</summary>
    /// <param name="notFound">Whether the variant read answers 404 (otherwise it answers another id).</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetStatusAsync_AnUnknownVariant_IsUnavailable(bool notFound)
    {
        using var harness = notFound
            ? Prepared(variant: LemonSqueezySamples.Error("Not Found"), variantStatus: HttpStatusCode.NotFound)
            : Prepared(variant: LemonSqueezySamples.Variant(id: "\"99\""));

        var report = await ReportAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.Contains("does not know the variant", report.Detail, StringComparison.Ordinal);
    }

    /// <summary>A missing or unusable setting is unavailable, names the setting, and makes no call.</summary>
    /// <param name="setting">The setting that is broken.</param>
    /// <param name="value">The value it holds, or <see langword="null"/> for none.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("test_api_key", null)]
    [InlineData("webhook_secret", null)]
    [InlineData("test_store_id", null)]
    [InlineData("test_variant_id", "not-a-number")]
    [InlineData("mode", "maybe")]
    public async Task GetStatusAsync_ABrokenSetting_IsUnavailableWithoutACall(string setting, string? value)
    {
        using var harness = new GatewayHarness(new Dictionary<string, string?> { [setting] = value });

        var report = await ReportAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.Contains(setting, report.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestApiKey, report.Detail, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A plugin store at 80 percent of the host's cap is degraded and says how many keys it holds; one key below it is
    /// healthy.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_APluginStoreAtEightyPercent_IsDegraded()
    {
        using var below = Prepared();
        using var at = Prepared();
        await FillAsync(below, LemonSqueezyConnectionCheck.WarnAtKeys - 1);
        await FillAsync(at, LemonSqueezyConnectionCheck.WarnAtKeys);

        var healthy = await ReportAsync(below);
        var degraded = await ReportAsync(at);

        Assert.Equal(800, LemonSqueezyConnectionCheck.WarnAtKeys);
        Assert.Equal(PluginHealth.Healthy, healthy.Health);
        Assert.Equal(PluginHealth.Degraded, degraded.Health);
        Assert.Contains("800 of the 1000 keys", degraded.Detail, StringComparison.Ordinal);
    }

    /// <summary>A host whose store cannot list keys is healthy but says the number of orders kept is not known.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AHostThatCannotListKeys_SaysTheNumberIsNotKnown()
    {
        using var harness = new GatewayHarness(store: new PlainPluginStore(new FakePluginStore()));
        harness.Handler.Reply(HttpMethod.Get, StorePath, HttpStatusCode.OK, LemonSqueezySamples.Store());
        harness.Handler.Reply(HttpMethod.Get, VariantPath, HttpStatusCode.OK, LemonSqueezySamples.Variant());

        var report = await ReportAsync(harness);

        Assert.Equal(PluginHealth.Healthy, report.Health);
        Assert.Contains("not known", report.Detail, StringComparison.Ordinal);
    }

    /// <summary>The live mode reads the store and the variant of live mode with the live key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_LiveMode_ReadsTheLiveStoreAndVariantWithTheLiveKey()
    {
        using var harness = new GatewayHarness(
            GatewayHarness.LiveWith((LemonSqueezyConfigKeys.Mode, "live")));
        harness.Handler.Reply(HttpMethod.Get, "/v1/stores/177", HttpStatusCode.OK, LemonSqueezySamples.Store("\"177\""));
        harness.Handler.Reply(HttpMethod.Get, "/v1/variants/188", HttpStatusCode.OK, LemonSqueezySamples.Variant("\"188\""));

        var report = await ReportAsync(harness);

        Assert.Equal(PluginHealth.Healthy, report.Health);
        Assert.All(harness.Handler.Requests, r => Assert.Equal("Bearer " + GatewayHarness.LiveApiKey, r.Headers["Authorization"]));
    }
}
