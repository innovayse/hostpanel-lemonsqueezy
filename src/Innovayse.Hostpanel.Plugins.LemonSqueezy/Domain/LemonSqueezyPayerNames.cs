namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// Decides whether the payer's name the host passed can prefill the checkout. A name is personal data, so it is sent
/// only to Lemon Squeezy, and one that cannot be a name is left out and the payer types it on the page, as before.
/// </summary>
internal static class LemonSqueezyPayerNames
{
    /// <summary>
    /// The longest a name may be. It is the plugin's own bound, not one Lemon Squeezy documents: it only keeps a
    /// hostile or broken value out of the request.
    /// </summary>
    public const int MaxLength = 128;

    /// <summary>Cleans the name the host gave for the checkout prefill.</summary>
    /// <param name="payerName">The name the host knows for the payer; may be <see langword="null"/>.</param>
    /// <returns>
    /// The trimmed name, or <see langword="null"/> when there is none or it cannot be a name: blank, too long, or with
    /// a control character inside.
    /// </returns>
    public static string? Prefill(string? payerName)
    {
        var name = payerName?.Trim();
        return string.IsNullOrEmpty(name) || name.Length > MaxLength || name.Any(char.IsControl) ? null : name;
    }
}
