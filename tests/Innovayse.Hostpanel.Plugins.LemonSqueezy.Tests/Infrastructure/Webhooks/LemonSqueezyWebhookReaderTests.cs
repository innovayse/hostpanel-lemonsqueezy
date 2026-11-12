using System.Text;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Webhooks;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Infrastructure.Webhooks;

/// <summary>The webhook reader takes only the members the plugin uses, exactly as sent.</summary>
public sealed class LemonSqueezyWebhookReaderTests
{
    /// <summary>Reads a body.</summary>
    /// <param name="json">The body text.</param>
    /// <returns>The delivery, or <see langword="null"/>.</returns>
    private static LemonSqueezyWebhookDelivery? Read(string json)
    {
        return new LemonSqueezyWebhookReader().Read(Encoding.UTF8.GetBytes(json));
    }

    /// <summary>A delivery is read member by member.</summary>
    [Fact]
    public void Read_ADelivery_IsReadMemberByMember()
    {
        var delivery = Read(LemonSqueezySamples.Webhook());

        Assert.Equal(
            new LemonSqueezyWebhookDelivery("order_created", true, "orders", "1234", 77, "paid", "INV-1001"), delivery);
    }

    /// <summary>
    /// The test mode flag is taken from <c>meta</c>, else from the order, else from its first item, and is unknown when
    /// none says it.
    /// </summary>
    [Fact]
    public void Read_TheTestFlag_ComesFromTheFirstPlaceThatSaysIt()
    {
        var fromMeta = Read("{\"meta\":{\"test_mode\":true},\"data\":{\"attributes\":{\"test_mode\":false}}}");
        var fromOrder = Read("{\"meta\":{},\"data\":{\"attributes\":{\"test_mode\":false,"
            + "\"first_order_item\":{\"test_mode\":true}}}}");
        var fromItem = Read("{\"data\":{\"attributes\":{\"first_order_item\":{\"test_mode\":true}}}}");
        var nowhere = Read("{\"meta\":{},\"data\":{\"attributes\":{}}}");

        Assert.True(fromMeta?.TestMode);
        Assert.False(fromOrder?.TestMode);
        Assert.True(fromItem?.TestMode);
        Assert.Null(nowhere?.TestMode);
    }

    /// <summary>A delivery with nothing in it is a delivery of nulls, which the endpoint then refuses.</summary>
    [Fact]
    public void Read_AnEmptyObject_IsADeliveryOfNothing()
    {
        Assert.Equal(new LemonSqueezyWebhookDelivery(null, null, null, null, null, null, null), Read("{}"));
    }

    /// <summary>Members the plugin does not use are ignored, including personal data.</summary>
    [Fact]
    public void Read_ExtraMembers_AreIgnored()
    {
        var delivery = Read("{\"meta\":{\"event_name\":\"order_created\",\"webhook_id\":\"x\"},"
            + "\"data\":{\"type\":\"orders\",\"id\":\"1\",\"attributes\":{\"user_email\":\"payer@example.test\"}},"
            + "\"links\":{}}");

        Assert.Equal("order_created", delivery?.EventName);
        Assert.Equal("1", delivery?.OrderId);
    }

    /// <summary>Anything that is not a JSON object of the delivery shape is not a delivery.</summary>
    /// <param name="json">The body text.</param>
    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("\"text\"")]
    [InlineData("{\"meta\":[]}")]
    [InlineData("{\"data\":{\"id\":1234}}")]
    [InlineData("{\"meta\":{\"test_mode\":\"yes\"}}")]
    public void Read_ABodyThatIsNotADelivery_IsNull(string json)
    {
        Assert.Null(Read(json));
    }

    /// <summary>The names of the members are matched exactly, so another case reads as nothing.</summary>
    [Fact]
    public void Read_TheNamesInAnotherCase_AreNotRead()
    {
        var delivery = Read("{\"META\":{\"event_name\":\"order_created\"},\"Data\":{\"id\":\"1\"}}");

        Assert.Equal(new LemonSqueezyWebhookDelivery(null, null, null, null, null, null, null), delivery);
    }
}
