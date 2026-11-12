using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>
/// Identifiers are read exactly: a checkout id is a hyphenated UUID, the others are plain positive numbers.
/// </summary>
public sealed class LemonSqueezyIdentifiersTests
{
    /// <summary>A hyphenated UUID is a checkout id.</summary>
    [Fact]
    public void IsCheckoutId_AHyphenatedUuid_IsAccepted()
    {
        Assert.True(LemonSqueezyIdentifiers.IsCheckoutId(LemonSqueezySamples.CheckoutId));
        Assert.True(LemonSqueezyIdentifiers.IsCheckoutId(LemonSqueezySamples.CheckoutId.ToUpperInvariant()));
    }

    /// <summary>Anything that is not a hyphenated UUID is refused, however much it looks like one.</summary>
    /// <param name="value">The text.</param>
    [Theory]
    [InlineData("5e8b546c-c561-4a2c-a586-40c18bb2a19")]
    [InlineData("5e8b546cc5614a2ca58640c18bb2a195")]
    [InlineData("{5e8b546c-c561-4a2c-a586-40c18bb2a195}")]
    [InlineData("5e8b546c-c561-4a2c-a586-40c18bb2a195 ")]
    [InlineData("../v1/orders")]
    [InlineData("1234")]
    [InlineData("")]
    [InlineData(null)]
    public void IsCheckoutId_AnythingElse_IsRefused(string? value)
    {
        Assert.False(LemonSqueezyIdentifiers.IsCheckoutId(value));
    }

    /// <summary>Plain positive numbers are read, up to 18 digits.</summary>
    /// <param name="value">The text.</param>
    /// <param name="expected">The number.</param>
    [Theory]
    [InlineData("1", 1L)]
    [InlineData("1234", 1234L)]
    [InlineData("999999999999999999", 999999999999999999L)]
    public void ReadNumber_PlainDigits_AreRead(string value, long expected)
    {
        Assert.Equal(expected, LemonSqueezyIdentifiers.ReadNumber(value));
    }

    /// <summary>
    /// Zero, a leading zero, a sign, a space, a fraction, an exponent, 19 digits, digits of another script or nothing
    /// is not a number.
    /// </summary>
    /// <param name="value">The text.</param>
    [Theory]
    [InlineData("0")]
    [InlineData("01")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData(" 1")]
    [InlineData("1 ")]
    [InlineData("1.5")]
    [InlineData("1e3")]
    [InlineData("1234567890123456789")]
    [InlineData("١٢")]
    [InlineData("")]
    [InlineData(null)]
    public void ReadNumber_AnythingElse_IsNotANumber(string? value)
    {
        Assert.Null(LemonSqueezyIdentifiers.ReadNumber(value));
    }
}
