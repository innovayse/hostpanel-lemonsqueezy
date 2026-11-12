using System.Diagnostics.CodeAnalysis;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// Knows the hosts of Lemon Squeezy, so the plugin only talks to the API host and never sends a payer to a foreign one.
/// </summary>
internal static class LemonSqueezyHosts
{
    /// <summary>The host of the API; both modes use it, the key decides which mode a call is made in.</summary>
    public const string ApiHost = "api.lemonsqueezy.com";

    /// <summary>The domain every store checkout page lives under, with the dot that separates the store name.</summary>
    private const string CheckoutDomain = ".lemonsqueezy.com";

    /// <summary>
    /// Tells whether an address is a checkout page of a store: an <c>https</c> URL on exactly one name below the
    /// Lemon Squeezy domain, which is not the API host. It must use the default https port and carry no user
    /// information, so it cannot reach another service on the same host or hide the real host behind a name.
    /// </summary>
    /// <param name="url">The address to check; may be <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when it is an https address of a store host, on the default port and with no user
    /// information.
    /// </returns>
    public static bool IsCheckoutUrl([NotNullWhen(true)] string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !uri.IsDefaultPort
            || uri.UserInfo.Length != 0)
        {
            return false;
        }

        var host = uri.Host;
        if (!host.EndsWith(CheckoutDomain, StringComparison.OrdinalIgnoreCase)
            || host.Equals(ApiHost, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var store = host[..^CheckoutDomain.Length];
        return store.Length > 0 && !store.Contains('.');
    }
}
