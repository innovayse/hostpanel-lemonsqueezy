using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>Amounts in cents are bounded: positive for a price, not negative for a refunded total.</summary>
public sealed class LemonSqueezyAmountsTests
{
    /// <summary>The bound is the largest 32-bit integer.</summary>
    [Fact]
    public void MaxMinor_TheConstant_IsTheLargest32BitInteger()
    {
        Assert.Equal(2147483647L, LemonSqueezyAmounts.MaxMinor);
    }

    /// <summary>A price is above zero and not above the bound; a missing one is not a price.</summary>
    [Fact]
    public void IsPositive_OnlyAmountsAboveZeroWithinTheBound_AreAccepted()
    {
        Assert.True(LemonSqueezyAmounts.IsPositive(1));
        Assert.True(LemonSqueezyAmounts.IsPositive(LemonSqueezyAmounts.MaxMinor));
        Assert.False(LemonSqueezyAmounts.IsPositive(0));
        Assert.False(LemonSqueezyAmounts.IsPositive(-1));
        Assert.False(LemonSqueezyAmounts.IsPositive(LemonSqueezyAmounts.MaxMinor + 1));
        Assert.False(LemonSqueezyAmounts.IsPositive(null));
    }

    /// <summary>A refunded total may be zero; a negative, a too large or a missing one is not accepted.</summary>
    [Fact]
    public void IsNotNegative_ZeroAndAmountsWithinTheBound_AreAccepted()
    {
        Assert.True(LemonSqueezyAmounts.IsNotNegative(0));
        Assert.True(LemonSqueezyAmounts.IsNotNegative(LemonSqueezyAmounts.MaxMinor));
        Assert.False(LemonSqueezyAmounts.IsNotNegative(-1));
        Assert.False(LemonSqueezyAmounts.IsNotNegative(LemonSqueezyAmounts.MaxMinor + 1));
        Assert.False(LemonSqueezyAmounts.IsNotNegative(null));
    }
}
