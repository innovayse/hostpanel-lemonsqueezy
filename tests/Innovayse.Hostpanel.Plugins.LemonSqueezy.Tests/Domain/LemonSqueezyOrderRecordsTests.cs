using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>The stored record of a payment attempt: the order id alone, or with the journal of a refund.</summary>
public sealed class LemonSqueezyOrderRecordsTests
{
    /// <summary>A record with no refund is the order id and nothing else, and reads back.</summary>
    [Fact]
    public void Write_AnOrderWithoutARefund_IsTheOrderIdAndReadsBack()
    {
        var text = LemonSqueezyOrderRecords.Write(new LemonSqueezyOrderRecord("1234", null));
        var record = LemonSqueezyOrderRecords.Read(text);

        Assert.Equal("1234", text);
        Assert.Equal("1234", record?.OrderId);
        Assert.Null(record?.Refund);
    }

    /// <summary>A record with a refund journal reads back with the same key and amount.</summary>
    [Fact]
    public void Write_AnOrderWithAJournal_ReadsBackWithTheSameJournal()
    {
        var refund = new LemonSqueezyRefundStart(LemonSqueezyOrderRecords.RefundKey("refund-0001"), 500, 500);

        var record = LemonSqueezyOrderRecords.Read(
            LemonSqueezyOrderRecords.Write(new LemonSqueezyOrderRecord("1234", refund)));

        Assert.Equal("1234", record?.OrderId);
        Assert.Equal(refund, record?.Refund);
    }

    /// <summary>The key of a refund is the lower case SHA-256 of the id, and differs for another id.</summary>
    [Fact]
    public void RefundKey_AnId_IsAStableDigestOfIt()
    {
        var key = LemonSqueezyOrderRecords.RefundKey("refund;0001");

        Assert.Equal(64, key.Length);
        Assert.Equal(key.ToLowerInvariant(), key);
        Assert.Equal(key, LemonSqueezyOrderRecords.RefundKey("refund;0001"));
        Assert.NotEqual(key, LemonSqueezyOrderRecords.RefundKey("refund;0002"));
    }

    /// <summary>Text this plugin did not write reads as no record.</summary>
    /// <param name="stored">The stored text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not an id")]
    [InlineData("0123")]
    [InlineData("1234;")]
    [InlineData("1234;abc;500")]
    [InlineData("1234;0000000000000000000000000000000000000000000000000000000000000000")]
    [InlineData("1234;0000000000000000000000000000000000000000000000000000000000000000;-5")]
    [InlineData("1234;0000000000000000000000000000000000000000000000000000000000000000;5")]
    [InlineData("1234;0000000000000000000000000000000000000000000000000000000000000000;5;-6")]
    [InlineData("1234;0000000000000000000000000000000000000000000000000000000000000000;5;6;7")]
    [InlineData("1234;000000000000000000000000000000000000000000000000000000000000000G;5;6")]
    public void Read_TextThatIsNotARecord_ReadsAsNothing(string? stored)
    {
        Assert.Null(LemonSqueezyOrderRecords.Read(stored));
    }
}
