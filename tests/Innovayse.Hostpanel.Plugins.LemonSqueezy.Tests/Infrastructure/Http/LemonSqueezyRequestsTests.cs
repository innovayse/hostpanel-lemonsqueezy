using System.Text.Json;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Http;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Infrastructure.Http;

/// <summary>The request bodies are the documented JSON:API documents, built from typed records.</summary>
public sealed class LemonSqueezyRequestsTests
{
    /// <summary>Builds a checkout order with any member replaced.</summary>
    /// <param name="orderNumber">The order number.</param>
    /// <param name="expiresAt">The expiry.</param>
    /// <returns>The checkout order.</returns>
    private static LemonSqueezyCheckoutOrder Order(string orderNumber, DateTimeOffset expiresAt)
    {
        return new LemonSqueezyCheckoutOrder(
            orderNumber,
            2500,
            "https://panel.example.test/return",
            "Hosting",
            77,
            88,
            true,
            expiresAt,
            null,
            null,
            null);
    }

    /// <summary>The whole checkout body is written exactly as documented, member by member.</summary>
    [Fact]
    public void CreateCheckout_TheBody_IsTheDocumentedJsonApiDocument()
    {
        var body = LemonSqueezyRequests.CreateCheckout(
            Order("INV-1", new DateTimeOffset(2026, 11, 13, 10, 0, 0, TimeSpan.Zero)));

        Assert.Equal(
            "{\"data\":{\"type\":\"checkouts\",\"attributes\":{\"custom_price\":2500,\"product_options\":"
            + "{\"name\":\"Hosting\",\"redirect_url\":\"https://panel.example.test/return\",\"enabled_variants\":[88]},"
            + "\"checkout_options\":{\"discount\":false},"
            + "\"checkout_data\":{\"custom\":{\"hostpanel_order\":\"INV-1\"}},"
            + "\"expires_at\":\"2026-11-13T10:00:00Z\","
            + "\"test_mode\":true},\"relationships\":{\"store\":{\"data\":{\"type\":\"stores\",\"id\":\"77\"}},"
            + "\"variant\":{\"data\":{\"type\":\"variants\",\"id\":\"88\"}}}}}",
            body);
    }

    /// <summary>The expiry is written in UTC whatever offset it carries, to the second.</summary>
    [Fact]
    public void CreateCheckout_TheExpiry_IsWrittenInUtc()
    {
        var expiresAt = new DateTimeOffset(2026, 11, 13, 14, 30, 59, 900, TimeSpan.FromHours(4));

        using var document = JsonDocument.Parse(LemonSqueezyRequests.CreateCheckout(Order("INV-1", expiresAt)));

        var written = document.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("expires_at");
        Assert.Equal("2026-11-13T10:30:59Z", written.GetString());
    }

    /// <summary>An order number with quotes, backslashes and non-ASCII characters survives as valid JSON.</summary>
    [Fact]
    public void CreateCheckout_AnAwkwardOrderNumber_RoundTrips()
    {
        const string number = "INV \"1\" \\ é中";

        using var document = JsonDocument.Parse(
            LemonSqueezyRequests.CreateCheckout(Order(number, DateTimeOffset.UnixEpoch)));

        var custom = document.RootElement.GetProperty("data").GetProperty("attributes")
            .GetProperty("checkout_data").GetProperty("custom");
        Assert.Equal(number, custom.GetProperty("hostpanel_order").GetString());
    }

    /// <summary>The refund body names the order and the amount, and nothing else.</summary>
    [Fact]
    public void RefundOrder_TheBody_IsTheDocumentedJsonApiDocument()
    {
        Assert.Equal(
            "{\"data\":{\"type\":\"orders\",\"id\":\"1234\",\"attributes\":{\"amount\":250}}}",
            LemonSqueezyRequests.RefundOrder("1234", 250));
    }

    /// <summary>An address and a locale are written where Lemon Squeezy documents them, and nowhere else.</summary>
    [Fact]
    public void CreateCheckout_AnEmailAndALocale_AreWrittenInTheirDocumentedMembers()
    {
        var order = Order("INV-1", DateTimeOffset.UnixEpoch) with { PayerEmail = "payer@example.test", Locale = "ru" };

        using var document = JsonDocument.Parse(LemonSqueezyRequests.CreateCheckout(order));

        var attributes = document.RootElement.GetProperty("data").GetProperty("attributes");
        var data = attributes.GetProperty("checkout_data");
        Assert.Equal("payer@example.test", data.GetProperty("email").GetString());
        Assert.Equal("INV-1", data.GetProperty("custom").GetProperty("hostpanel_order").GetString());
        Assert.Equal("ru", attributes.GetProperty("checkout_options").GetProperty("locale").GetString());
        Assert.False(attributes.GetProperty("checkout_options").GetProperty("discount").GetBoolean());
    }

    /// <summary>Without an address and a locale the members are left out, not written as null.</summary>
    [Fact]
    public void CreateCheckout_NoEmailAndNoLocale_LeavesTheMembersOut()
    {
        var body = LemonSqueezyRequests.CreateCheckout(Order("INV-1", DateTimeOffset.UnixEpoch));

        Assert.DoesNotContain("email", body, StringComparison.Ordinal);
        Assert.DoesNotContain("locale", body, StringComparison.Ordinal);
    }

    /// <summary>The payer's name is written in <c>checkout_data.name</c>, and left out when there is none.</summary>
    [Fact]
    public void CreateCheckout_AName_IsWrittenInItsDocumentedMemberAndLeftOutWhenAbsent()
    {
        var named = Order("INV-1", DateTimeOffset.UnixEpoch) with { PayerName = "Anna Petrosyan" };

        using var document = JsonDocument.Parse(LemonSqueezyRequests.CreateCheckout(named));

        var data = document.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("checkout_data");
        Assert.Equal("Anna Petrosyan", data.GetProperty("name").GetString());
        Assert.False(data.TryGetProperty("email", out _));

        using var unnamed = JsonDocument.Parse(
            LemonSqueezyRequests.CreateCheckout(Order("INV-1", DateTimeOffset.UnixEpoch)));
        var unnamedData = unnamed.RootElement.GetProperty("data").GetProperty("attributes")
            .GetProperty("checkout_data");
        Assert.False(unnamedData.TryGetProperty("name", out _));
    }

    /// <summary>The billing country is written in <c>checkout_data.billing_address.country</c> and left out when absent.</summary>
    [Fact]
    public void CreateCheckout_ACountry_IsWrittenInItsDocumentedMemberAndLeftOutWhenAbsent()
    {
        var withCountry = Order("INV-1", DateTimeOffset.UnixEpoch) with { BillingCountry = "AM" };

        using var document = JsonDocument.Parse(LemonSqueezyRequests.CreateCheckout(withCountry));
        using var without = JsonDocument.Parse(
            LemonSqueezyRequests.CreateCheckout(Order("INV-1", DateTimeOffset.UnixEpoch)));

        var data = document.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("checkout_data");
        Assert.Equal("AM", data.GetProperty("billing_address").GetProperty("country").GetString());
        var plain = without.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("checkout_data");
        Assert.False(plain.TryGetProperty("billing_address", out _));
    }
}
