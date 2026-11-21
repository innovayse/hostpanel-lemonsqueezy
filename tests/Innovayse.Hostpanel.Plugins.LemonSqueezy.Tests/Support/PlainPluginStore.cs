using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>
/// The store of a host that offers no expiry and no conditional write: it shows only the plain
/// <see cref="IPluginStore"/> of the store it wraps, so a test can see how the plugin refuses an older host.
/// </summary>
internal sealed class PlainPluginStore : IPluginStore
{
    /// <summary>The store that keeps the values.</summary>
    private readonly IPluginStore _inner;

    /// <summary>Initializes the plain view.</summary>
    /// <param name="inner">The store that keeps the values.</param>
    public PlainPluginStore(IPluginStore inner)
    {
        _inner = inner;
    }

    /// <inheritdoc/>
    public Task<string?> GetAsync(string key, CancellationToken ct)
    {
        return _inner.GetAsync(key, ct);
    }

    /// <inheritdoc/>
    public Task SetAsync(string key, string value, CancellationToken ct)
    {
        return _inner.SetAsync(key, value, ct);
    }

    /// <inheritdoc/>
    public Task<bool> RemoveAsync(string key, CancellationToken ct)
    {
        return _inner.RemoveAsync(key, ct);
    }
}
