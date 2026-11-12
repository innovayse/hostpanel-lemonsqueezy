using System.Text.RegularExpressions;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>The currencies are matched exactly and carry the numeric codes the host uses.</summary>
public sealed class LemonSqueezyCurrenciesTests
{
    /// <summary>A supported currency is found by its exact alphabetic code, with its numeric code.</summary>
    /// <param name="alpha">The alphabetic code.</param>
    /// <param name="numeric">The numeric code.</param>
    [Theory]
    [InlineData("USD", "840")]
    [InlineData("EUR", "978")]
    [InlineData("GBP", "826")]
    [InlineData("AUD", "036")]
    [InlineData("CAD", "124")]
    [InlineData("CHF", "756")]
    [InlineData("DKK", "208")]
    [InlineData("NOK", "578")]
    [InlineData("NZD", "554")]
    [InlineData("PLN", "985")]
    [InlineData("SEK", "752")]
    [InlineData("SGD", "702")]
    public void FromAlpha_ASupportedCode_AnswersItsNumericCode(string alpha, string numeric)
    {
        var currency = LemonSqueezyCurrencies.FromAlpha(alpha);

        Assert.NotNull(currency);
        Assert.Equal(alpha, currency.Alpha);
        Assert.Equal(numeric, currency.Numeric);
    }

    /// <summary>A code in another case, with spaces or a suffix, or an unsupported one, is not a currency.</summary>
    /// <param name="alpha">The code.</param>
    [Theory]
    [InlineData("usd")]
    [InlineData("Usd")]
    [InlineData(" USD")]
    [InlineData("USD ")]
    [InlineData("USDX")]
    [InlineData("JPY")]
    [InlineData("")]
    [InlineData(null)]
    public void FromAlpha_AnythingButAnExactSupportedCode_IsNotACurrency(string? alpha)
    {
        Assert.Null(LemonSqueezyCurrencies.FromAlpha(alpha));
    }

    /// <summary>Every numeric code has three digits, as ISO 4217 writes it.</summary>
    /// <param name="alpha">The alphabetic code.</param>
    [Theory]
    [InlineData("AUD")]
    [InlineData("CAD")]
    [InlineData("CHF")]
    [InlineData("DKK")]
    [InlineData("EUR")]
    [InlineData("GBP")]
    [InlineData("NOK")]
    [InlineData("NZD")]
    [InlineData("PLN")]
    [InlineData("SEK")]
    [InlineData("SGD")]
    [InlineData("USD")]
    public void FromAlpha_EveryNumericCode_HasThreeDigits(string alpha)
    {
        var currency = LemonSqueezyCurrencies.FromAlpha(alpha);

        Assert.NotNull(currency);
        Assert.Matches(new Regex("^[0-9]{3}$"), currency.Numeric);
    }
}
