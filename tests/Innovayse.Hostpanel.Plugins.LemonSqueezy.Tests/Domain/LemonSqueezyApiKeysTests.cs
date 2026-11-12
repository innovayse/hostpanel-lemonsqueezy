using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>An API key must be able to travel in an Authorization header, in a plausible length.</summary>
public sealed class LemonSqueezyApiKeysTests
{
    /// <summary>Visible ASCII characters in a plausible length are well formed.</summary>
    [Fact]
    public void IsWellFormed_VisibleAsciiInAPlausibleLength_IsAccepted()
    {
        Assert.True(LemonSqueezyApiKeys.IsWellFormed(GatewayHarness.TestApiKey));
        Assert.True(LemonSqueezyApiKeys.IsWellFormed(new string('k', 16)));
        Assert.True(LemonSqueezyApiKeys.IsWellFormed(new string('k', 8192)));
    }

    /// <summary>
    /// A key that is too short or too long, or holds a space, a control character or a non-ASCII one, is not.
    /// </summary>
    [Fact]
    public void IsWellFormed_AnythingElse_IsRefused()
    {
        Assert.False(LemonSqueezyApiKeys.IsWellFormed(new string('k', 15)));
        Assert.False(LemonSqueezyApiKeys.IsWellFormed(new string('k', 8193)));
        Assert.False(LemonSqueezyApiKeys.IsWellFormed("key with a space inside"));
        Assert.False(LemonSqueezyApiKeys.IsWellFormed("key-with-a-line-break\n-inside"));
        Assert.False(LemonSqueezyApiKeys.IsWellFormed("key-with-a-non-ascii-ü-character"));
        Assert.False(LemonSqueezyApiKeys.IsWellFormed(string.Empty));
    }
}
