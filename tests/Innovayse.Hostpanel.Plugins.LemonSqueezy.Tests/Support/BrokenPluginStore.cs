using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>
/// A store that holds nothing and fails every write with a fault that is not its quota, the way a store that is down
/// does.
/// </summary>
internal sealed class BrokenPluginStore : IPluginStoreAdvanced
{
    /// <inheritdoc/>
    public Task<string?> GetAsync(string key, CancellationToken ct)
    {
        return Task.FromResult<string?>(null);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">Always: the store is down.</exception>
    public Task SetAsync(string key, string value, CancellationToken ct)
    {
        throw new InvalidOperationException("The store is down.");
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">Always: the store is down.</exception>
    public Task SetAsync(string key, string value, TimeSpan timeToLive, CancellationToken ct)
    {
        throw new InvalidOperationException("The store is down.");
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, int limit, CancellationToken ct)
    {
        return Task.FromResult<IReadOnlyList<string>>([]);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">Always: the store is down.</exception>
    public Task<bool> SetIfAbsentAsync(string key, string value, TimeSpan? timeToLive, CancellationToken ct)
    {
        throw new InvalidOperationException("The store is down.");
    }

    /// <inheritdoc/>
    public Task<bool> RemoveAsync(string key, CancellationToken ct)
    {
        return Task.FromResult(false);
    }
}
