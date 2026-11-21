using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>The payer's name prefills the checkout only when it can be a name; anything else is left out.</summary>
public sealed class LemonSqueezyPayerNamesTests
{
    /// <summary>A name is kept, without the spaces around it.</summary>
    /// <param name="input">The name the host passed.</param>
    /// <param name="expected">The name that is sent.</param>
    [Theory]
    [InlineData("Anna Petrosyan", "Anna Petrosyan")]
    [InlineData("  Anna Petrosyan  ", "Anna Petrosyan")]
    [InlineData("Example Ltd", "Example Ltd")]
    public void Prefill_AName_IsKeptTrimmed(string input, string expected)
    {
        Assert.Equal(expected, LemonSqueezyPayerNames.Prefill(input));
    }

    /// <summary>Nothing, blank text and text with a control character are left out.</summary>
    /// <param name="input">The text the host passed.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Anna\nBcc: x")]
    [InlineData("Anna\u0000")]
    public void Prefill_SomethingThatIsNotAName_IsLeftOut(string? input)
    {
        Assert.Null(LemonSqueezyPayerNames.Prefill(input));
    }

    /// <summary>A name of the longest length is kept, and a longer one is left out.</summary>
    [Fact]
    public void Prefill_TheLength_IsBounded()
    {
        var longest = new string('a', LemonSqueezyPayerNames.MaxLength);

        Assert.Equal(longest, LemonSqueezyPayerNames.Prefill(longest));
        Assert.Null(LemonSqueezyPayerNames.Prefill(longest + "a"));
    }
}
