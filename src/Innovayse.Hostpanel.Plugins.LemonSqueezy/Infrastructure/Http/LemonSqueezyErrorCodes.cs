namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Http;

/// <summary>
/// Checks the error title and the source pointer of a failure answer against allow lists before they enter a message or
/// a log line. A body can carry anything, so nothing is repeated unless it is exactly a value written out below.
/// </summary>
internal static class LemonSqueezyErrorCodes
{
    /// <summary>
    /// The titles of the errors Lemon Squeezy answers with, the reason phrases of the HTTP statuses it uses.
    /// </summary>
    private static readonly HashSet<string> Titles = new(StringComparer.Ordinal)
    {
        "Bad Request",
        "Unauthorized",
        "Forbidden",
        "Not Found",
        "Method Not Allowed",
        "Conflict",
        "Unprocessable Entity",
        "Too Many Requests",
        "Internal Server Error",
        "Bad Gateway",
        "Service Unavailable",
        "Gateway Timeout",
    };

    /// <summary>
    /// The pointers to the members of the requests this plugin sends, which Lemon Squeezy names when it refuses a
    /// member. Only a pointer the plugin could have caused is worth repeating.
    /// </summary>
    private static readonly HashSet<string> Pointers = new(StringComparer.Ordinal)
    {
        "/data/attributes/custom_price",
        "/data/attributes/expires_at",
        "/data/attributes/test_mode",
        "/data/attributes/product_options/name",
        "/data/attributes/product_options/redirect_url",
        "/data/attributes/product_options/enabled_variants",
        "/data/attributes/checkout_options/discount",
        "/data/attributes/checkout_options/locale",
        "/data/attributes/checkout_data/email",
        "/data/attributes/checkout_data/custom",
        "/data/attributes/amount",
        "/data/relationships/store",
        "/data/relationships/variant",
    };

    /// <summary>Accepts an error title only when it is exactly one on the allow list.</summary>
    /// <param name="title">The title as Lemon Squeezy sent it; may be <see langword="null"/>.</param>
    /// <returns>The title itself when it is on the list, otherwise <see langword="null"/>.</returns>
    public static string? AcceptTitle(string? title)
    {
        return title is not null && Titles.Contains(title) ? title : null;
    }

    /// <summary>Accepts a source pointer only when it is exactly one on the allow list.</summary>
    /// <param name="pointer">The pointer as Lemon Squeezy sent it; may be <see langword="null"/>.</param>
    /// <returns>The pointer itself when it is on the list, otherwise <see langword="null"/>.</returns>
    public static string? AcceptPointer(string? pointer)
    {
        return pointer is not null && Pointers.Contains(pointer) ? pointer : null;
    }
}
