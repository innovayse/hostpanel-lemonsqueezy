using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>The payer's billing country prefills the checkout only as an ISO 3166-1 alpha-2 code.</summary>
public sealed class LemonSqueezyBillingCountriesTests
{
    /// <summary>A two letter code is kept in upper case, without the spaces around it.</summary>
    /// <param name="input">The country the host passed.</param>
    /// <param name="expected">The code that is sent.</param>
    [Theory]
    [InlineData("AM", "AM")]
    [InlineData("am", "AM")]
    [InlineData(" de ", "DE")]
    public void Prefill_ATwoLetterCode_IsKeptInUpperCase(string input, string expected)
    {
        Assert.Equal(expected, LemonSqueezyBillingCountries.Prefill(input));
    }

    /// <summary>Nothing, a name, a numeric code and anything that is not two ASCII letters are left out.</summary>
    /// <param name="input">The text the host passed.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("ARM")]
    [InlineData("Armenia")]
    [InlineData("51")]
    [InlineData("A1")]
    [InlineData("ÉÉ")]
    public void Prefill_AnythingThatIsNotAnAlpha2Code_IsLeftOut(string? input)
    {
        Assert.Null(LemonSqueezyBillingCountries.Prefill(input));
    }
}
