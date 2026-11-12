using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>
/// The product name of a checkout is the invoice text, or else the order number, cut to a safe length.
/// </summary>
public sealed class LemonSqueezyProductNamesTests
{
    /// <summary>The invoice text is used, trimmed.</summary>
    [Fact]
    public void For_AnInvoiceText_IsUsedTrimmed()
    {
        Assert.Equal("Hosting, one month", LemonSqueezyProductNames.For("  Hosting, one month ", "INV-1"));
    }

    /// <summary>Without an invoice text the order number is the name.</summary>
    /// <param name="description">The invoice text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void For_NoUsableInvoiceText_IsTheOrderNumber(string? description)
    {
        Assert.Equal("INV-1", LemonSqueezyProductNames.For(description, "INV-1"));
    }

    /// <summary>A long text is cut to the bound.</summary>
    [Fact]
    public void For_ALongText_IsCutToTheBound()
    {
        var name = LemonSqueezyProductNames.For(new string('a', 300), "INV-1");

        Assert.Equal(LemonSqueezyProductNames.MaxLength, name.Length);
    }

    /// <summary>The cut never splits a surrogate pair, which would leave half a character.</summary>
    [Fact]
    public void For_ACutThatWouldSplitASurrogatePair_StopsBeforeIt()
    {
        var text = new string('a', LemonSqueezyProductNames.MaxLength - 1) + "\U0001F34B" + "tail";

        var name = LemonSqueezyProductNames.For(text, "INV-1");

        Assert.Equal(LemonSqueezyProductNames.MaxLength - 1, name.Length);
        Assert.DoesNotContain(name, c => char.IsSurrogate(c));
    }
}
