using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>The payer's address prefills the checkout only when it can be an address; anything else is left out.</summary>
public sealed class LemonSqueezyPayerEmailsTests
{
    /// <summary>An address of the usual shape is kept, without the spaces around it.</summary>
    /// <param name="input">The address the host passed.</param>
    /// <param name="expected">The address that is sent.</param>
    [Theory]
    [InlineData("payer@example.test", "payer@example.test")]
    [InlineData("  payer@example.test  ", "payer@example.test")]
    [InlineData("a@b", "a@b")]
    public void Prefill_AnAddress_IsKeptTrimmed(string input, string expected)
    {
        Assert.Equal(expected, LemonSqueezyPayerEmails.Prefill(input));
    }

    /// <summary>Nothing, blank text and text that cannot be an address are left out.</summary>
    /// <param name="input">The text the host passed.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no-at-sign")]
    [InlineData("@example.test")]
    [InlineData("payer@")]
    [InlineData("a@b@c")]
    [InlineData("pay er@example.test")]
    [InlineData("payer@example.test\nBcc: x@example.test")]
    public void Prefill_SomethingThatIsNotAnAddress_IsLeftOut(string? input)
    {
        Assert.Null(LemonSqueezyPayerEmails.Prefill(input));
    }

    /// <summary>An address of the longest length is kept, and a longer one is left out.</summary>
    [Fact]
    public void Prefill_TheLength_IsBounded()
    {
        var longest = new string('a', LemonSqueezyPayerEmails.MaxLength - "@b".Length) + "@b";

        Assert.Equal(longest, LemonSqueezyPayerEmails.Prefill(longest));
        Assert.Null(LemonSqueezyPayerEmails.Prefill("a" + longest));
    }
}
