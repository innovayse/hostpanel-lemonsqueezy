namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>
/// An <see cref="IHttpClientFactory"/> that hands out one prepared client and remembers the names it was asked for, the
/// way the host's factory is asked for the client of a plugin.
/// </summary>
internal sealed class FakeHttpClientFactory : IHttpClientFactory
{
    /// <summary>The client every request for a client answers.</summary>
    private readonly HttpClient _client;

    /// <summary>The names the factory was asked for, oldest first.</summary>
    private readonly List<string> _requestedNames = [];

    /// <summary>Initializes the factory.</summary>
    /// <param name="client">The client to hand out.</param>
    public FakeHttpClientFactory(HttpClient client)
    {
        _client = client;
    }

    /// <summary>Gets the names the factory was asked for, oldest first.</summary>
    public IReadOnlyList<string> RequestedNames => _requestedNames;

    /// <inheritdoc/>
    public HttpClient CreateClient(string name)
    {
        _requestedNames.Add(name);
        return _client;
    }
}
