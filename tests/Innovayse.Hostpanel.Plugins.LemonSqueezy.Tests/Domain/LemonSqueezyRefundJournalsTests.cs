using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>The journal of a refund: its key under the order, its text, and the digest of the refund id.</summary>
public sealed class LemonSqueezyRefundJournalsTests
{
    /// <summary>A journal reads back with the same key, amount and expected total.</summary>
    [Fact]
    public void Write_AJournal_ReadsBackTheSame()
    {
        var journal = new LemonSqueezyRefundStart(LemonSqueezyRefundJournals.RefundKey("refund-0001"), 500, 700);

        var read = LemonSqueezyRefundJournals.Read(LemonSqueezyRefundJournals.Write(journal));

        Assert.Equal(journal, read);
    }

    /// <summary>The key of a refund is the lower case SHA-256 of the id, and differs for another id.</summary>
    [Fact]
    public void RefundKey_AnId_IsAStableDigestOfIt()
    {
        var key = LemonSqueezyRefundJournals.RefundKey("refund;0001");

        Assert.Equal(64, key.Length);
        Assert.Equal(key.ToLowerInvariant(), key);
        Assert.Equal(key, LemonSqueezyRefundJournals.RefundKey("refund;0001"));
        Assert.NotEqual(key, LemonSqueezyRefundJournals.RefundKey("refund;0002"));
    }

    /// <summary>The journal key is made from the order id, and an id that is not an order id is refused.</summary>
    [Fact]
    public void Key_AnOrderId_IsThePrefixAndTheId()
    {
        Assert.Equal("lsq:refund:1234", LemonSqueezyRefundJournals.Key("1234"));
        Assert.Throws<ArgumentException>(() => LemonSqueezyRefundJournals.Key("0123"));
        Assert.Throws<ArgumentException>(() => LemonSqueezyRefundJournals.Key("12;34"));
    }

    /// <summary>Every journal key starts with exactly one partition.</summary>
    [Fact]
    public void KeyPartitions_EveryJournalKey_StartsWithExactlyOnePartition()
    {
        Assert.Equal(9, LemonSqueezyRefundJournals.KeyPartitions.Count);

        foreach (var id in new[] { "1", "29", "345", "4567", "999999999999999999" })
        {
            var key = LemonSqueezyRefundJournals.Key(id);

            Assert.Single(LemonSqueezyRefundJournals.KeyPartitions, p => key.StartsWith(p, StringComparison.Ordinal));
        }
    }

    /// <summary>Text this plugin did not write reads as no journal.</summary>
    /// <param name="stored">The stored text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc;5;6")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000;-5;6")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000;5")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000;5;6;7")]
    [InlineData("000000000000000000000000000000000000000000000000000000000000000G;5;6")]
    public void Read_TextThatIsNotAJournal_ReadsAsNothing(string? stored)
    {
        Assert.Null(LemonSqueezyRefundJournals.Read(stored));
    }

    /// <summary>The journal an earlier release kept in the record is read only for the order it names.</summary>
    [Fact]
    public void ReadLegacy_AJournalInARecordOfAnEarlierRelease_IsReadOnlyForItsOrder()
    {
        var key = LemonSqueezyRefundJournals.RefundKey("refund-0001");
        var stored = "1234;" + key + ";500;700";

        Assert.Equal(new LemonSqueezyRefundStart(key, 500, 700), LemonSqueezyRefundJournals.ReadLegacy(stored, "1234"));
        Assert.Null(LemonSqueezyRefundJournals.ReadLegacy(stored, "5678"));
        Assert.Null(LemonSqueezyRefundJournals.ReadLegacy("1234", "1234"));
        Assert.Null(LemonSqueezyRefundJournals.ReadLegacy(null, "1234"));
        Assert.Null(LemonSqueezyRefundJournals.ReadLegacy("1234;abc;5;6", "1234"));
    }
}
