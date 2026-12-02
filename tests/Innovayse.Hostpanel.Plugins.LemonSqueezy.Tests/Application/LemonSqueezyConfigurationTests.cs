using System.Net;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Application;

/// <summary>
/// The settings: what each one defaults to, what makes one refused before any call, and that a refusal names the
/// setting and never repeats its value.
/// </summary>
public sealed class LemonSqueezyConfigurationTests
{
    /// <summary>The currency defaults to US dollars and answers its numeric code.</summary>
    [Fact]
    public void CurrencyCode_NoCurrencySaved_IsUsDollars()
    {
        using var harness = new GatewayHarness(
            new Dictionary<string, string?> { [LemonSqueezyConfigKeys.Currency] = null });

        Assert.Equal("840", harness.Gateway.CurrencyCode);
    }

    /// <summary>A saved currency is answered with its numeric code.</summary>
    [Fact]
    public void CurrencyCode_AnEuroCurrency_IsTheEuroCode()
    {
        using var harness = new GatewayHarness(
            new Dictionary<string, string?> { [LemonSqueezyConfigKeys.Currency] = "EUR" });

        Assert.Equal("978", harness.Gateway.CurrencyCode);
    }

    /// <summary>
    /// A currency in the wrong case or one the plugin does not charge in is refused, naming the setting.
    /// </summary>
    /// <param name="currency">The saved value.</param>
    [Theory]
    [InlineData("usd")]
    [InlineData("JPY")]
    [InlineData("US Dollar")]
    public void CurrencyCode_AnUnusableCurrency_IsRefusedNamingTheSetting(string currency)
    {
        using var harness = new GatewayHarness(
            new Dictionary<string, string?> { [LemonSqueezyConfigKeys.Currency] = currency });

        var refusal = Assert.Throws<LemonSqueezyRejectedException>(() => harness.Gateway.CurrencyCode);

        Assert.Equal("SettingInvalid", refusal.Rejection.ToString());
        Assert.Equal(LemonSqueezyConfigKeys.Currency, refusal.Setting);
        Assert.DoesNotContain(currency, refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A mode that is not exactly <c>test</c> or <c>live</c> is refused, so a typo cannot reach live money.
    /// </summary>
    /// <param name="mode">The saved value.</param>
    [Theory]
    [InlineData("Live")]
    [InlineData("production")]
    [InlineData("sandbox")]
    public async Task GetStatusAsync_AnUnknownMode_IsRefusedBeforeAnyCall(string mode)
    {
        using var harness = new GatewayHarness(
            new Dictionary<string, string?> { [LemonSqueezyConfigKeys.Mode] = mode });

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.GetStatusAsync(LemonSqueezySamples.CheckoutId, CancellationToken.None));

        Assert.Equal("SettingInvalid", refusal.Rejection.ToString());
        Assert.Equal(LemonSqueezyConfigKeys.Mode, refusal.Setting);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>An empty mode means test mode, so a half configured plugin moves no real money.</summary>
    [Fact]
    public async Task GetStatusAsync_NoModeSaved_UsesTheTestKey()
    {
        using var harness = new GatewayHarness(
            new Dictionary<string, string?> { [LemonSqueezyConfigKeys.Mode] = null });
        harness.Handler.Reply(
            HttpMethod.Get, GatewayHarness.CheckoutPath, HttpStatusCode.NotFound,
            LemonSqueezySamples.Error("Not Found"));

        await harness.Gateway.GetStatusAsync(LemonSqueezySamples.CheckoutId, CancellationToken.None);

        Assert.Equal("Bearer " + GatewayHarness.TestApiKey, harness.Handler.Requests[0].Headers["Authorization"]);
    }

    /// <summary>
    /// A setting the mode needs that is missing or not usable is refused before any call, naming the setting.
    /// </summary>
    /// <param name="key">The setting key.</param>
    /// <param name="value">The saved value, or <see langword="null"/> for none.</param>
    /// <param name="rejection">The name of the refusal.</param>
    [Theory]
    [InlineData(LemonSqueezyConfigKeys.TestApiKey, null, "SettingMissing")]
    [InlineData(LemonSqueezyConfigKeys.TestApiKey, "   ", "SettingMissing")]
    [InlineData(LemonSqueezyConfigKeys.TestApiKey, "a key with spaces inside", "SettingInvalid")]
    [InlineData(LemonSqueezyConfigKeys.TestApiKey, "short", "SettingInvalid")]
    [InlineData(LemonSqueezyConfigKeys.TestStoreId, null, "SettingMissing")]
    [InlineData(LemonSqueezyConfigKeys.TestStoreId, "my-store", "SettingInvalid")]
    [InlineData(LemonSqueezyConfigKeys.TestStoreId, "0", "SettingInvalid")]
    [InlineData(LemonSqueezyConfigKeys.TestStoreId, "12.5", "SettingInvalid")]
    public async Task GetStatusAsync_AnUnusableSetting_IsRefusedNamingTheSetting(
        string key, string? value, string rejection)
    {
        using var harness = new GatewayHarness(new Dictionary<string, string?> { [key] = value });

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.GetStatusAsync(LemonSqueezySamples.CheckoutId, CancellationToken.None));

        Assert.Equal(rejection, refusal.Rejection.ToString());
        Assert.Equal(key, refusal.Setting);
        Assert.Empty(harness.Handler.Requests);
        if (!string.IsNullOrWhiteSpace(value))
        {
            Assert.DoesNotContain(value, refusal.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>The variant is needed to create a checkout, and only then.</summary>
    /// <param name="value">The saved value, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("variant")]
    [InlineData("-3")]
    public async Task CreatePaymentAsync_AnUnusableVariant_IsRefusedBeforeAnyCall(string? value)
    {
        using var harness = new GatewayHarness(
            new Dictionary<string, string?> { [LemonSqueezyConfigKeys.TestVariantId] = value });

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.CreatePaymentAsync(
                LemonSqueezyCreatePaymentTests.Instruction(), CancellationToken.None));

        Assert.Equal(LemonSqueezyConfigKeys.TestVariantId, refusal.Setting);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>The same key saved for both modes is refused, since the modes could not be told apart.</summary>
    [Fact]
    public async Task GetStatusAsync_TheSameKeyForBothModes_IsRefused()
    {
        var settings = GatewayHarness.LiveWith((LemonSqueezyConfigKeys.LiveApiKey, GatewayHarness.TestApiKey));
        using var harness = new GatewayHarness(settings);

        var refusal = await Assert.ThrowsAsync<LemonSqueezyRejectedException>(
            () => harness.Gateway.GetStatusAsync(LemonSqueezySamples.CheckoutId, CancellationToken.None));

        Assert.Equal("SameKeyForBothModes", refusal.Rejection.ToString());
        Assert.DoesNotContain(GatewayHarness.TestApiKey, refusal.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>The settings of the mode that is not in use never make a call for the mode in use fail.</summary>
    [Fact]
    public async Task GetStatusAsync_ABrokenSettingOfTheOtherMode_DoesNotFailTheModeInUse()
    {
        using var harness = new GatewayHarness(new Dictionary<string, string?>
        {
            [LemonSqueezyConfigKeys.LiveApiKey] = "a key with spaces inside",
            [LemonSqueezyConfigKeys.LiveStoreId] = "not a number",
        });
        harness.Handler.Reply(
            HttpMethod.Get, GatewayHarness.CheckoutPath, HttpStatusCode.NotFound,
            LemonSqueezySamples.Error("Not Found"));

        var status = await harness.Gateway.GetStatusAsync(LemonSqueezySamples.CheckoutId, CancellationToken.None);

        Assert.Equal("Declined", status.State.ToString());
        Assert.Single(harness.Handler.Requests);
    }

    /// <summary>The gateway asks the host's factory for the client named after the plugin id.</summary>
    [Fact]
    public async Task GetStatusAsync_TheHttpClient_IsTheOneNamedAfterThePlugin()
    {
        using var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, GatewayHarness.CheckoutPath, HttpStatusCode.NotFound,
            LemonSqueezySamples.Error("Not Found"));

        await harness.Gateway.GetStatusAsync(LemonSqueezySamples.CheckoutId, CancellationToken.None);

        Assert.Equal("lemonsqueezy", Assert.Single(harness.Factory.RequestedNames));
    }

    /// <summary>
    /// The host asks <see cref="IPaymentPlugin.AcceptsCurrency"/> before it offers the gateway for an invoice: only
    /// the numeric code of the configured currency is accepted, nothing else.
    /// </summary>
    /// <param name="configured">The currency setting.</param>
    /// <param name="numeric">The numeric code that is asked about.</param>
    /// <param name="expected">Whether it is accepted.</param>
    [Theory]
    [InlineData("USD", "840", true)]
    [InlineData("USD", "978", false)]
    [InlineData("EUR", "978", true)]
    [InlineData("EUR", "840", false)]
    [InlineData("EUR", "USD", false)]
    [InlineData("EUR", "", false)]
    public void AcceptsCurrency_OnlyTheConfiguredCurrency_IsAccepted(string configured, string numeric, bool expected)
    {
        using var harness = new GatewayHarness(
            new Dictionary<string, string?> { [LemonSqueezyConfigKeys.Currency] = configured });

        Assert.Equal(expected, ((IPaymentPlugin)harness.Gateway).AcceptsCurrency(numeric));
    }
}
