using System.Text;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>
/// The webhook signature is the lower case hexadecimal HMAC SHA-256 of the raw body, compared exactly.
/// </summary>
public sealed class LemonSqueezyWebhookSignatureTests
{
    /// <summary>The body the tests sign.</summary>
    private const string Body = "{\"meta\":{\"event_name\":\"order_created\"}}";

    /// <summary>The signature computed here matches the published HMAC SHA-256 test vector.</summary>
    [Fact]
    public void Compute_TheKnownVector_MatchesTheDigest()
    {
        var body = Encoding.UTF8.GetBytes("The quick brown fox jumps over the lazy dog");

        var signature = LemonSqueezyWebhookSignature.Compute(body, "key");

        Assert.Equal("f7bc83f430538424b13298e6aa6fb143ef4d59a14946175997479dbc2d1a3cd8", signature);
    }

    /// <summary>The signature of a body and a secret is accepted.</summary>
    [Fact]
    public void IsValid_TheRightSignature_IsAccepted()
    {
        var signature = LemonSqueezySamples.Sign(Body);

        Assert.True(LemonSqueezyWebhookSignature.IsValid(
            Encoding.UTF8.GetBytes(Body), signature, LemonSqueezySamples.WebhookSecret));
    }

    /// <summary>A signature made with another secret, over another body, or by hand is refused.</summary>
    [Fact]
    public void IsValid_AWrongSignature_IsRefused()
    {
        var bytes = Encoding.UTF8.GetBytes(Body);
        var secret = LemonSqueezySamples.WebhookSecret;

        var otherSecret = LemonSqueezySamples.Sign(Body, "another-secret");
        var otherBody = LemonSqueezySamples.Sign(Body + " ");

        Assert.False(LemonSqueezyWebhookSignature.IsValid(bytes, otherSecret, secret));
        Assert.False(LemonSqueezyWebhookSignature.IsValid(bytes, otherBody, secret));
        Assert.False(LemonSqueezyWebhookSignature.IsValid(bytes, new string('0', 64), secret));
    }

    /// <summary>
    /// A signature that is missing, empty, too short, too long, upper case or not hexadecimal is refused, whatever it
    /// is made of.
    /// </summary>
    [Fact]
    public void IsValid_AMalformedSignature_IsRefused()
    {
        var bytes = Encoding.UTF8.GetBytes(Body);
        var secret = LemonSqueezySamples.WebhookSecret;
        var right = LemonSqueezySamples.Sign(Body);

        Assert.False(LemonSqueezyWebhookSignature.IsValid(bytes, null, secret));
        Assert.False(LemonSqueezyWebhookSignature.IsValid(bytes, string.Empty, secret));
        Assert.False(LemonSqueezyWebhookSignature.IsValid(bytes, right[..63], secret));
        Assert.False(LemonSqueezyWebhookSignature.IsValid(bytes, right + "0", secret));
        Assert.False(LemonSqueezyWebhookSignature.IsValid(bytes, right.ToUpperInvariant(), secret));
        Assert.False(LemonSqueezyWebhookSignature.IsValid(bytes, new string('z', 64), secret));
        Assert.False(LemonSqueezyWebhookSignature.IsValid(bytes, "sha256=" + right, secret));
    }
}
