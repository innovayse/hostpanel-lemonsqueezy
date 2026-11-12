using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>The status and event words are read by exact match with the words Lemon Squeezy documents.</summary>
public sealed class LemonSqueezyStatusWordsTests
{
    /// <summary>Every documented order status word is read as its own status.</summary>
    /// <param name="word">The word.</param>
    /// <param name="expected">The name of the status the word stands for.</param>
    [Theory]
    [InlineData("pending", "Pending")]
    [InlineData("failed", "Failed")]
    [InlineData("paid", "Paid")]
    [InlineData("refunded", "Refunded")]
    [InlineData("partial_refund", "PartialRefund")]
    [InlineData("fraudulent", "Fraudulent")]
    public void Order_ADocumentedWord_IsReadAsItsStatus(string word, string expected)
    {
        Assert.Equal(expected, LemonSqueezyStatusWords.Order(word).ToString());
    }

    /// <summary>
    /// A word that is not exactly a documented one is unknown: another case, spaces, a list, the enum member name, or
    /// nothing at all. An unknown status is never read as success.
    /// </summary>
    /// <param name="word">The word.</param>
    [Theory]
    [InlineData("Paid")]
    [InlineData("PAID")]
    [InlineData(" paid")]
    [InlineData("paid ")]
    [InlineData("paid\n")]
    [InlineData("paid,failed")]
    [InlineData("partial refund")]
    [InlineData("partial-refund")]
    [InlineData("PartialRefund")]
    [InlineData("refunded_")]
    [InlineData("1")]
    [InlineData("")]
    [InlineData(null)]
    public void Order_AnythingButADocumentedWord_IsUnknown(string? word)
    {
        Assert.Equal("Unknown", LemonSqueezyStatusWords.Order(word).ToString());
    }

    /// <summary>Both documented event names are read as their own event.</summary>
    /// <param name="word">The event name.</param>
    /// <param name="expected">The name of the event the word stands for.</param>
    [Theory]
    [InlineData("order_created", "OrderCreated")]
    [InlineData("order_refunded", "OrderRefunded")]
    public void Event_ADocumentedName_IsReadAsItsEvent(string word, string expected)
    {
        Assert.Equal(expected, LemonSqueezyStatusWords.Event(word).ToString());
    }

    /// <summary>An event name that is not exactly a documented one is unknown.</summary>
    /// <param name="word">The event name.</param>
    [Theory]
    [InlineData("Order_Created")]
    [InlineData("order_created ")]
    [InlineData("OrderCreated")]
    [InlineData("subscription_created")]
    [InlineData("")]
    [InlineData(null)]
    public void Event_AnythingButADocumentedName_IsUnknown(string? word)
    {
        Assert.Equal("Unknown", LemonSqueezyStatusWords.Event(word).ToString());
    }
}
