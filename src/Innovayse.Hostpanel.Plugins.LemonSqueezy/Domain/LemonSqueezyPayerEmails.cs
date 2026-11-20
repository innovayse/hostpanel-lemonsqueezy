namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// Decides whether the payer's e-mail address the host passed can prefill the checkout. An address is personal data, so
/// it is sent only to Lemon Squeezy, and one that cannot be an address is left out and the payer types it on the page,
/// as before.
/// </summary>
internal static class LemonSqueezyPayerEmails
{
    /// <summary>The longest an e-mail address may be (RFC 5321); a longer text is not sent.</summary>
    public const int MaxLength = 254;

    /// <summary>The character that separates the local part of an address from its domain.</summary>
    private const char AtSign = '@';

    /// <summary>Cleans the address the host gave for the checkout prefill.</summary>
    /// <param name="payerEmail">The address the host knows for the payer; may be <see langword="null"/>.</param>
    /// <returns>
    /// The trimmed address, or <see langword="null"/> when there is none or it has no shape of an address: blank, too
    /// long, with a space or a control character inside, or without exactly one at sign between two non-empty parts.
    /// </returns>
    public static string? Prefill(string? payerEmail)
    {
        var email = payerEmail?.Trim();
        if (string.IsNullOrEmpty(email)
            || email.Length > MaxLength
            || email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            return null;
        }

        var at = email.IndexOf(AtSign);
        return at > 0 && at == email.LastIndexOf(AtSign) && at < email.Length - 1 ? email : null;
    }
}
