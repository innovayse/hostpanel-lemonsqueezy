using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>The reference of a refund is made from the order and the refunded total, which a retry repeats.</summary>
public sealed class LemonSqueezyRefundReferencesTests
{
    /// <summary>The reference carries the prefix, the order id and the total.</summary>
    [Fact]
    public void For_AnOrderAndATotal_BuildsTheReference()
    {
        Assert.Equal("lsq-refund-1234-600", LemonSqueezyRefundReferences.For("1234", 600));
    }

    /// <summary>Another order or another total gives another reference, the same inputs give the same one.</summary>
    [Fact]
    public void For_DifferentInputs_GiveDifferentReferences()
    {
        Assert.Equal(LemonSqueezyRefundReferences.For("1234", 600), LemonSqueezyRefundReferences.For("1234", 600));
        Assert.NotEqual(LemonSqueezyRefundReferences.For("1234", 600), LemonSqueezyRefundReferences.For("1234", 700));
        Assert.NotEqual(LemonSqueezyRefundReferences.For("1234", 600), LemonSqueezyRefundReferences.For("5678", 600));
    }
}
