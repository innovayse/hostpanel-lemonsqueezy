using Hostpanel.Sdk.Plugins.Host;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>
/// A stand-in for the host facts of a host that also offers <see cref="IPluginHostPaymentApi"/>: it remembers every
/// gateway order the plugin asked it to read.
/// </summary>
internal sealed class RecordingPaymentHost : FakePluginHost, IPluginHostPaymentApi
{
    /// <summary>The requests made so far, in order.</summary>
    private readonly List<string> _requests = new();

    /// <summary>Gets the gateway order ids the plugin asked the host to read, in order.</summary>
    public IReadOnlyList<string> Requests => _requests;

    /// <inheritdoc/>
    public Task RequestOrderReadAsync(string gatewayOrderId, CancellationToken ct)
    {
        _requests.Add(gatewayOrderId);
        return Task.CompletedTask;
    }
}
