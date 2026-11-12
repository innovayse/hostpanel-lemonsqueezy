using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>A payer is only ever sent to a checkout page of a store on the Lemon Squeezy domain.</summary>
public sealed class LemonSqueezyHostsTests
{
    /// <summary>The API host is the one the client checks every answer against.</summary>
    [Fact]
    public void ApiHost_TheConstant_IsTheDocumentedApiHost()
    {
        Assert.Equal("api.lemonsqueezy.com", LemonSqueezyHosts.ApiHost);
    }

    /// <summary>An https address of one store name below the domain is a checkout page.</summary>
    /// <param name="url">The address.</param>
    [Theory]
    [InlineData("https://synthetic-store.lemonsqueezy.com/checkout/custom/abc?signature=1")]
    [InlineData("https://Store-1.LemonSqueezy.com/checkout/buy/abc")]
    [InlineData("https://s.lemonsqueezy.com")]
    public void IsCheckoutUrl_AnHttpsStoreAddress_IsAccepted(string url)
    {
        Assert.True(LemonSqueezyHosts.IsCheckoutUrl(url));
    }

    /// <summary>
    /// Anything else is refused: clear text, another host, the bare domain, the API host, a deeper name, a look-alike,
    /// another port, user information or an address that is not absolute.
    /// </summary>
    /// <param name="url">The address.</param>
    [Theory]
    [InlineData("http://synthetic-store.lemonsqueezy.com/checkout")]
    [InlineData("https://evil.example/checkout")]
    [InlineData("https://lemonsqueezy.com/checkout")]
    [InlineData("https://.lemonsqueezy.com/checkout")]
    [InlineData("https://api.lemonsqueezy.com/v1/orders")]
    [InlineData("https://API.lemonsqueezy.com/v1/orders")]
    [InlineData("https://a.b.lemonsqueezy.com/checkout")]
    [InlineData("https://synthetic-store.lemonsqueezy.com.evil.example/checkout")]
    [InlineData("https://notlemonsqueezy.com/checkout")]
    [InlineData("https://xlemonsqueezy.com/checkout")]
    [InlineData("https://synthetic-store.lemonsqueezy.com:8443/checkout")]
    [InlineData("https://user@synthetic-store.lemonsqueezy.com/checkout")]
    [InlineData("https://synthetic-store.lemonsqueezy.com@evil.example/checkout")]
    [InlineData("//synthetic-store.lemonsqueezy.com/checkout")]
    [InlineData("/checkout/custom/abc")]
    [InlineData("")]
    [InlineData(null)]
    public void IsCheckoutUrl_AnythingElse_IsRefused(string? url)
    {
        Assert.False(LemonSqueezyHosts.IsCheckoutUrl(url));
    }
}
