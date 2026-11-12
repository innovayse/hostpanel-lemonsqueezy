using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Http;
using Microsoft.Extensions.Time.Testing;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>An API client wired to the fake Lemon Squeezy and a fake clock, ready for one test.</summary>
internal sealed class ApiClientRig : IDisposable
{
    /// <summary>The key the client is built with; tests assert it never leaks.</summary>
    public const string ApiKey = "client-key-SyntheticValue-0003";

    /// <summary>The HTTP client the API client sends through; it owns the fake handler.</summary>
    private readonly HttpClient _http;

    /// <summary>Initializes the rig.</summary>
    public ApiClientRig()
    {
        _http = new HttpClient(Handler);
        Client = new LemonSqueezyApiClient(_http, ApiKey, Logger, new PluginHttp(Time));
    }

    /// <summary>Gets the fake Lemon Squeezy the client talks to.</summary>
    public FakeHttpMessageHandler Handler { get; } = new();

    /// <summary>Gets the logger that keeps every line the client writes.</summary>
    public RecordingLogger<LemonSqueezyApiClient> Logger { get; } = new();

    /// <summary>Gets the clock the request timeout of the client runs on.</summary>
    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.Zero));

    /// <summary>Gets the client under test.</summary>
    public LemonSqueezyApiClient Client { get; }

    /// <summary>Disposes the HTTP client, and with it the fake handler.</summary>
    public void Dispose()
    {
        _http.Dispose();
    }
}
