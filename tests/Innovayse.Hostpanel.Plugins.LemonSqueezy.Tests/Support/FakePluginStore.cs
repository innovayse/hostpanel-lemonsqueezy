using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>
/// A stand-in for the store of a host that offers expiry and a conditional write: it keeps values in memory, counts
/// the writes, remembers the time to live of each key, refuses a write of a new key once it holds
/// <see cref="MaxKeys"/> keys, the way the host's quota does, and can be told to refuse every write, so a test can
/// reach the failure a full store has.
/// </summary>
internal sealed class FakePluginStore : IPluginStoreAdvanced
{
    /// <summary>The values written so far, by key.</summary>
    private readonly Dictionary<string, string> _values = new();

    /// <summary>The time to live each key was last written with; a key written without one is absent.</summary>
    private readonly Dictionary<string, TimeSpan> _lifetimes = new();

    /// <summary>The writes and removals made so far, in order, each as <c>set key</c> or <c>remove key</c>.</summary>
    private readonly List<string> _operations = new();

    /// <summary>Gets or sets the most keys the store holds; a write of a new key beyond it throws.</summary>
    public int MaxKeys { get; set; } = int.MaxValue;

    /// <summary>Gets or sets a value that makes every write throw, as a store whose quota is used up does.</summary>
    public bool FailWrites { get; set; }

    /// <summary>
    /// Gets or sets what runs just before a conditional write looks at the key, so a test can let another writer take
    /// the key first.
    /// </summary>
    public Action? BeforeConditionalWrite { get; set; }

    /// <summary>Gets the values written so far, by key.</summary>
    public IReadOnlyDictionary<string, string> Values => _values;

    /// <summary>Gets the time to live each key was last written with; a key written without one is absent.</summary>
    public IReadOnlyDictionary<string, TimeSpan> Lifetimes => _lifetimes;

    /// <summary>
    /// Gets the writes and removals made so far, in order, each as <c>set key</c> or <c>remove key</c>.
    /// </summary>
    public IReadOnlyList<string> Operations => _operations;

    /// <summary>Gets how many times a value was written.</summary>
    public int Writes { get; private set; }

    /// <summary>
    /// Lets time pass the way the host's store does: every key whose time to live is not longer than the time that
    /// passed is gone, and a key written without one stays.
    /// </summary>
    /// <param name="elapsed">The time that passed.</param>
    public void Elapse(TimeSpan elapsed)
    {
        foreach (var key in _lifetimes.Where(pair => pair.Value <= elapsed).Select(pair => pair.Key).ToList())
        {
            _values.Remove(key);
            _lifetimes.Remove(key);
        }
    }

    /// <inheritdoc/>
    public Task<string?> GetAsync(string key, CancellationToken ct)
    {
        return Task.FromResult(_values.TryGetValue(key, out var value) ? value : null);
    }

    /// <inheritdoc/>
    /// <exception cref="PluginStoreQuotaException">
    /// The store is set to refuse writes, or the key is new and the store already holds its maximum.
    /// </exception>
    public Task SetAsync(string key, string value, CancellationToken ct)
    {
        Put(key, value, null);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    /// <exception cref="PluginStoreQuotaException">
    /// The store is set to refuse writes, or the key is new and the store already holds its maximum.
    /// </exception>
    public Task SetAsync(string key, string value, TimeSpan timeToLive, CancellationToken ct)
    {
        Put(key, value, timeToLive);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    /// <exception cref="PluginStoreQuotaException">
    /// The store is set to refuse writes, or the key is new and the store already holds its maximum.
    /// </exception>
    public Task<bool> SetIfAbsentAsync(string key, string value, TimeSpan? timeToLive, CancellationToken ct)
    {
        BeforeConditionalWrite?.Invoke();
        if (_values.ContainsKey(key))
        {
            return Task.FromResult(false);
        }

        Put(key, value, timeToLive);
        return Task.FromResult(true);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, int limit, CancellationToken ct)
    {
        IReadOnlyList<string> keys = _values.Keys
            .Where(k => k.StartsWith(prefix, StringComparison.Ordinal))
            .Take(limit)
            .ToList();
        return Task.FromResult(keys);
    }

    /// <inheritdoc/>
    public Task<bool> RemoveAsync(string key, CancellationToken ct)
    {
        _operations.Add("remove " + key);
        _lifetimes.Remove(key);
        return Task.FromResult(_values.Remove(key));
    }

    /// <summary>Writes a value, replacing its time to live, after the quota checks.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    /// <param name="timeToLive">The time to live, or <see langword="null"/> for none.</param>
    /// <exception cref="PluginStoreQuotaException">
    /// The store is set to refuse writes, or the key is new and the store already holds its maximum.
    /// </exception>
    private void Put(string key, string value, TimeSpan? timeToLive)
    {
        if (FailWrites || (!_values.ContainsKey(key) && _values.Count >= MaxKeys))
        {
            throw new PluginStoreQuotaException();
        }

        _values[key] = value;
        if (timeToLive is { } lifetime)
        {
            _lifetimes[key] = lifetime;
        }
        else
        {
            _lifetimes.Remove(key);
        }

        _operations.Add("set " + key);
        Writes++;
    }
}
