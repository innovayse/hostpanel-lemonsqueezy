namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// Decides whether the payer's billing country the host passed can prefill the checkout. Lemon Squeezy documents
/// <c>checkout_data.billing_address.country</c> as an ISO 3166-1 alpha-2 code, so anything of another shape is left out
/// and the payer picks the country on the page, as before.
/// </summary>
internal static class LemonSqueezyBillingCountries
{
    /// <summary>The length of an ISO 3166-1 alpha-2 code.</summary>
    public const int CodeLength = 2;

    /// <summary>Cleans the country the host gave for the checkout prefill.</summary>
    /// <param name="billingCountry">The country the host knows for the payer; may be <see langword="null"/>.</param>
    /// <returns>
    /// The code in upper case, or <see langword="null"/> when there is none or it is not two ASCII letters.
    /// </returns>
    public static string? Prefill(string? billingCountry)
    {
        var code = billingCountry?.Trim();
        if (code is null || code.Length != CodeLength || !code.All(char.IsAsciiLetter))
        {
            return null;
        }

        return code.ToUpperInvariant();
    }
}
