using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>The stored record of a payment attempt is the order id and nothing else.</summary>
public sealed class LemonSqueezyOrderRecordsTests
{
    /// <summary>A record is the order id and nothing else, and reads back.</summary>
    [Fact]
    public void Write_AnOrder_IsTheOrderIdAndReadsBack()
    {
        var text = LemonSqueezyOrderRecords.Write(new LemonSqueezyOrderRecord("1234"));
        var record = LemonSqueezyOrderRecords.Read(text);

        Assert.Equal("1234", text);
        Assert.Equal("1234", record?.OrderId);
    }

    /// <summary>Text that is not an order id reads as no record.</summary>
    /// <param name="stored">The stored text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not an id")]
    [InlineData("0123")]
    [InlineData("1234;")]
    [InlineData("1234;abc;500")]
    public void Read_TextThatIsNotAnOrderId_ReadsAsNothing(string? stored)
    {
        Assert.Null(LemonSqueezyOrderRecords.Read(stored));
    }

    /// <summary>
    /// A record an earlier release wrote with a refund in flight reads as its order, so it is not written over and the
    /// journal in it is not lost.
    /// </summary>
    [Fact]
    public void Read_ARecordOfAnEarlierReleaseWithAJournal_ReadsAsItsOrder()
    {
        var key = LemonSqueezyRefundJournals.RefundKey("refund-0001");

        var record = LemonSqueezyOrderRecords.Read("1234;" + key + ";500;500");

        Assert.Equal("1234", record?.OrderId);
    }
}
