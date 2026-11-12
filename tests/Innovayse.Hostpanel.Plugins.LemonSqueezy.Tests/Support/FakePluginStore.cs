using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>
/// A stand-in for the host's plugin store: it keeps values in memory, counts the writes, refuses a write of a new key
/// once it holds <see cref="MaxKeys"/> keys, the way the host's quota does, and can be told to fail every write, so a
/// test can reach the failures a real store has.
/// </summary>
internal sealed class FakePluginStore : IPluginStore
{
    /// <summary>The values written so far, by key.</summary>
    private readonly Dictionary<string, string> _values = new();

    /// <summary>The writes and removals made so far, in order, each as <c>set key</c> or <c>remove key</c>.</summary>
    private readonly List<string> _operations = new();

    /// <summary>Gets or sets the most keys the store holds; a write of a new key beyond it throws.</summary>
    public int MaxKeys { get; set; } = int.MaxValue;

    /// <summary>Gets or sets a value that makes every write throw, as a store that is down does.</summary>
    public bool FailWrites { get; set; }

    /// <summary>Gets the values written so far, by key.</summary>
    public IReadOnlyDictionary<string, string> Values => _values;

    /// <summary>
    /// Gets the writes and removals made so far, in order, each as <c>set key</c> or <c>remove key</c>.
    /// </summary>
    public IReadOnlyList<string> Operations => _operations;

    /// <summary>Gets how many times a value was written.</summary>
    public int Writes { get; private set; }

    /// <inheritdoc/>
    public Task<string?> GetAsync(string key, CancellationToken ct)
    {
        return Task.FromResult(_values.TryGetValue(key, out var value) ? value : null);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    /// The store is set to fail writes, or the key is new and the store already holds its maximum.
    /// </exception>
    public Task SetAsync(string key, string value, CancellationToken ct)
    {
        if (FailWrites)
        {
            throw new InvalidOperationException("SECRET-STORE-DETAIL: the write fails.");
        }

        if (!_values.ContainsKey(key) && _values.Count >= MaxKeys)
        {
            throw new InvalidOperationException("The plugin store quota is used up.");
        }

        _values[key] = value;
        _operations.Add("set " + key);
        Writes++;
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<bool> RemoveAsync(string key, CancellationToken ct)
    {
        _operations.Add("remove " + key);
        return Task.FromResult(_values.Remove(key));
    }
}
