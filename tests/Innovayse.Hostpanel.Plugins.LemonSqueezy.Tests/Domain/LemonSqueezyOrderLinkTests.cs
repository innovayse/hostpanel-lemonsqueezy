using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>The order number travels in the custom data and keys the store, so it is bounded and digested.</summary>
public sealed class LemonSqueezyOrderLinkTests
{
    /// <summary>The characters the store allows in a key.</summary>
    private static readonly Regex KeyCharacters = new("^[A-Za-z0-9.:_-]{1,200}$");

    /// <summary>The name of the custom data member is the one the checkout and the webhook agree on.</summary>
    [Fact]
    public void CustomDataKey_TheConstant_IsTheAgreedName()
    {
        Assert.Equal("hostpanel_order", LemonSqueezyOrderLink.CustomDataKey);
    }

    /// <summary>Short text without control characters or surrounding spaces can be an order number.</summary>
    /// <param name="orderNumber">The text.</param>
    [Theory]
    [InlineData("INV-1001")]
    [InlineData("a")]
    [InlineData("order number with spaces inside")]
    [InlineData("ünï")]
    public void IsOrderNumber_ShortPlainText_IsAccepted(string orderNumber)
    {
        Assert.True(LemonSqueezyOrderLink.IsOrderNumber(orderNumber));
        Assert.True(LemonSqueezyOrderLink.IsOrderNumber(new string('a', LemonSqueezyOrderLink.MaxOrderNumberLength)));
    }

    /// <summary>Nothing, too long, a control character or a space at either end is not an order number.</summary>
    /// <param name="orderNumber">The text.</param>
    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData(" INV-1")]
    [InlineData("INV-1 ")]
    [InlineData("INV\n1")]
    [InlineData("INV\t1")]
    [InlineData("INV\u00001")]
    public void IsOrderNumber_AnythingElse_IsRefused(string? orderNumber)
    {
        Assert.False(LemonSqueezyOrderLink.IsOrderNumber(orderNumber));
        Assert.False(
            LemonSqueezyOrderLink.IsOrderNumber(new string('a', LemonSqueezyOrderLink.MaxOrderNumberLength + 1)));
    }

    /// <summary>
    /// The store key is the digest of the number behind a fixed prefix, in the characters the store allows.
    /// </summary>
    [Fact]
    public void StoreKey_AnOrderNumber_IsADigestInTheAllowedCharacters()
    {
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("INV-1001"))).ToLowerInvariant();

        var key = LemonSqueezyOrderLink.StoreKey("INV-1001");

        Assert.Equal("lsq:order:" + digest, key);
        Assert.Equal(74, key.Length);
        Assert.Matches(KeyCharacters, key);
    }

    /// <summary>The same number always gives the same key and two numbers never share one.</summary>
    [Fact]
    public void StoreKey_TwoNumbers_GiveTwoKeysAndEachIsStable()
    {
        Assert.Equal(LemonSqueezyOrderLink.StoreKey("INV-1"), LemonSqueezyOrderLink.StoreKey("INV-1"));
        Assert.NotEqual(LemonSqueezyOrderLink.StoreKey("INV-1"), LemonSqueezyOrderLink.StoreKey("INV-2"));
        Assert.NotEqual(LemonSqueezyOrderLink.StoreKey("INV-1"), LemonSqueezyOrderLink.StoreKey("inv-1"));
    }

    /// <summary>A text that is not an order number is refused instead of being keyed.</summary>
    [Fact]
    public void StoreKey_ATextThatIsNotAnOrderNumber_Throws()
    {
        Assert.Throws<ArgumentException>(() => LemonSqueezyOrderLink.StoreKey(string.Empty));
        Assert.Throws<ArgumentException>(() => LemonSqueezyOrderLink.StoreKey(" INV-1"));
    }


    /// <summary>
    /// The partitions are valid key prefixes, and every order record key and every checkout hint key starts with
    /// exactly one of them.
    /// </summary>
    [Fact]
    public void KeyPartitions_EveryStoreKey_StartsWithExactlyOnePartition()
    {
        Assert.Equal(32, LemonSqueezyOrderLink.KeyPartitions.Count);
        Assert.All(LemonSqueezyOrderLink.KeyPartitions, partition => Assert.Matches(KeyCharacters, partition));

        for (var i = 0; i < 200; i++)
        {
            var record = LemonSqueezyOrderLink.StoreKey("INV-" + i);
            var hint = LemonSqueezyOrderLink.CheckoutKey("INV-" + i);

            Assert.Single(LemonSqueezyOrderLink.KeyPartitions, p => record.StartsWith(p, StringComparison.Ordinal));
            Assert.Single(LemonSqueezyOrderLink.KeyPartitions, p => hint.StartsWith(p, StringComparison.Ordinal));
        }
    }

    /// <summary>The checkout hint key is a stable digest like the record key, with a prefix of its own.</summary>
    [Fact]
    public void CheckoutKey_AnOrderNumber_IsAStableDigestApartFromTheRecordKey()
    {
        var key = LemonSqueezyOrderLink.CheckoutKey("INV-1001");

        Assert.StartsWith("lsq:checkout:", key, StringComparison.Ordinal);
        Assert.Matches(KeyCharacters, key);
        Assert.Equal(key, LemonSqueezyOrderLink.CheckoutKey("INV-1001"));
        Assert.NotEqual(key, LemonSqueezyOrderLink.CheckoutKey("INV-1002"));
        Assert.NotEqual(LemonSqueezyOrderLink.StoreKey("INV-1001"), key);
        Assert.Throws<ArgumentException>(() => LemonSqueezyOrderLink.CheckoutKey(" INV-1"));
    }
}
