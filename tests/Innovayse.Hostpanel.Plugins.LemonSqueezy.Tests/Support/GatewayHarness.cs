using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>
/// A gateway wired to the fake Lemon Squeezy, a fake store and a fake clock, with test mode settings, ready for one
/// test.
/// </summary>
internal sealed class GatewayHarness : IDisposable
{
    /// <summary>The test mode API key every harness is configured with; tests assert it never leaks.</summary>
    public const string TestApiKey = "test-key-SyntheticValue-0001";

    /// <summary>
    /// The live mode API key a test saves with <see cref="LiveSettings"/>; tests assert it never leaks.
    /// </summary>
    public const string LiveApiKey = "live-key-SyntheticValue-0002";

    /// <summary>The id of the live mode store saved with <see cref="LiveSettings"/>.</summary>
    public const long LiveStoreId = 177;

    /// <summary>The path of the sample checkout.</summary>
    public static readonly string CheckoutPath = "/v1/checkouts/" + LemonSqueezySamples.CheckoutId;

    /// <summary>The path of the sample order.</summary>
    public static readonly string OrderPath = "/v1/orders/" + LemonSqueezySamples.OrderId;

    /// <summary>The path that refunds the sample order.</summary>
    public static readonly string RefundPath = OrderPath + "/refund";

    /// <summary>
    /// The HTTP client the gateway sends through; it owns the fake handler and is disposed with the harness.
    /// </summary>
    private readonly HttpClient _http;

    /// <summary>Initializes the harness.</summary>
    /// <param name="overrides">Settings to replace; a <see langword="null"/> value removes the setting.</param>
    /// <param name="store">
    /// The store the gateway is given instead of <see cref="Store"/>, for a host whose store is another kind;
    /// <see langword="null"/> gives it <see cref="Store"/>.
    /// </param>
    public GatewayHarness(IReadOnlyDictionary<string, string?>? overrides = null, IPluginStore? store = null)
    {
        var settings = new Dictionary<string, string?>
        {
            [Key(LemonSqueezyConfigKeys.Mode)] = "test",
            [Key(LemonSqueezyConfigKeys.Currency)] = "USD",
            [Key(LemonSqueezyConfigKeys.TestApiKey)] = TestApiKey,
            [Key(LemonSqueezyConfigKeys.TestStoreId)] = "77",
            [Key(LemonSqueezyConfigKeys.TestVariantId)] = "88",
            [Key(LemonSqueezyConfigKeys.WebhookSecret)] = LemonSqueezySamples.WebhookSecret,
        };
        foreach (var (name, value) in overrides ?? new Dictionary<string, string?>())
        {
            settings[Key(name)] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        _http = new HttpClient(Handler);
        Factory = new FakeHttpClientFactory(_http);
        Gateway = new LemonSqueezyPaymentGateway(configuration, Logger, Factory, store ?? Store, Time);
    }

    /// <summary>
    /// Gets the settings that set up live mode beside test mode; mix them into the overrides of a harness.
    /// </summary>
    public static IReadOnlyDictionary<string, string?> LiveSettings { get; } = new Dictionary<string, string?>
    {
        [LemonSqueezyConfigKeys.LiveApiKey] = LiveApiKey,
        [LemonSqueezyConfigKeys.LiveStoreId] = "177",
        [LemonSqueezyConfigKeys.LiveVariantId] = "188",
    };

    /// <summary>Gets the fake Lemon Squeezy the gateway talks to.</summary>
    public FakeHttpMessageHandler Handler { get; } = new();

    /// <summary>Gets the logger that keeps every line the gateway writes.</summary>
    public RecordingLogger<LemonSqueezyPaymentGateway> Logger { get; } = new();

    /// <summary>Gets the plugin store the gateway records orders in and reads them from.</summary>
    public FakePluginStore Store { get; } = new();

    /// <summary>Gets the clock the gateway measures its timeouts and the expiry of a checkout with.</summary>
    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// Gets the client factory the gateway was built with, which remembers the names it was asked for.
    /// </summary>
    public FakeHttpClientFactory Factory { get; }

    /// <summary>Gets the gateway under test.</summary>
    public LemonSqueezyPaymentGateway Gateway { get; }

    /// <summary>Builds a set of overrides that is <see cref="LiveSettings"/> plus some more.</summary>
    /// <param name="more">The settings to add or replace.</param>
    /// <returns>The overrides.</returns>
    public static IReadOnlyDictionary<string, string?> LiveWith(params (string Key, string? Value)[] more)
    {
        var overrides = new Dictionary<string, string?>(LiveSettings);
        foreach (var (key, value) in more)
        {
            overrides[key] = value;
        }

        return overrides;
    }

    /// <summary>Disposes the HTTP client, and with it the fake handler.</summary>
    public void Dispose()
    {
        _http.Dispose();
    }

    /// <summary>Builds the full configuration key of a setting, the way the SDK base class reads it.</summary>
    /// <param name="name">The setting key.</param>
    /// <returns>The key.</returns>
    private static string Key(string name)
    {
        return $"integration:{LemonSqueezyPaymentGateway.PluginId}:{name}";
    }
}
