using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// Checks the <c>X-Signature</c> of a webhook: the lower case hexadecimal HMAC SHA-256 of the raw request body, made
/// with the signing secret of the webhook. The comparison takes the same time whatever the two texts share.
/// </summary>
internal static class LemonSqueezyWebhookSignature
{
    /// <summary>The length of a hexadecimal SHA-256 digest.</summary>
    public const int HexLength = 64;

    /// <summary>Computes the signature Lemon Squeezy sends for a body.</summary>
    /// <param name="body">The raw request body, byte for byte as it arrived.</param>
    /// <param name="secret">The signing secret of the webhook; never written to a log or a message.</param>
    /// <returns>The 64 character lower case hexadecimal digest.</returns>
    public static string Compute(ReadOnlySpan<byte> body, string secret)
    {
        var digest = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body);
        return Convert.ToHexString(digest).ToLowerInvariant();
    }

    /// <summary>
    /// Tells whether a signature is the one a body and a secret give. The signature must be exactly 64 lower case
    /// hexadecimal characters, as Lemon Squeezy sends it; anything else, including the same digest in upper case, is
    /// not accepted.
    /// </summary>
    /// <param name="body">The raw request body, byte for byte as it arrived.</param>
    /// <param name="signature">The header value; may be <see langword="null"/> when the header is missing.</param>
    /// <param name="secret">The signing secret of the webhook; never written to a log or a message.</param>
    /// <returns><see langword="true"/> when the signature matches.</returns>
    public static bool IsValid(ReadOnlySpan<byte> body, string? signature, string secret)
    {
        if (signature is not { Length: HexLength })
        {
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Compute(body, secret));
        return CryptographicOperations.FixedTimeEquals(expected, Encoding.UTF8.GetBytes(signature));
    }
}
