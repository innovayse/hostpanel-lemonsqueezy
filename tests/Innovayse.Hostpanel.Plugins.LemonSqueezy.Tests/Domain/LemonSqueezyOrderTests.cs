using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>What an order says the payer paid for the invoice, with the tax a store adds on top left out.</summary>
public sealed class LemonSqueezyOrderTests
{
    /// <summary>Builds an order with the amounts a test sets.</summary>
    /// <param name="total">The total, tax included.</param>
    /// <param name="subtotal">The subtotal, before tax.</param>
    /// <param name="taxInclusive">Whether the tax is inside the price.</param>
    /// <returns>The order.</returns>
    private static LemonSqueezyOrder Order(long? total, long? subtotal, bool? taxInclusive)
    {
        return new LemonSqueezyOrder("1", 77, "paid", "USD", total, 0, true, subtotal, taxInclusive);
    }

    /// <summary>With the tax inside the price the invoice amount is the total.</summary>
    [Fact]
    public void InvoiceAmountMinor_TaxInsideThePrice_IsTheTotal()
    {
        Assert.Equal(2500, Order(2500, 2083, true).InvoiceAmountMinor);
    }

    /// <summary>With tax added on top the invoice amount is the subtotal, never the total with the tax.</summary>
    [Fact]
    public void InvoiceAmountMinor_TaxOnTop_IsTheSubtotal()
    {
        Assert.Equal(2500, Order(3000, 2500, false).InvoiceAmountMinor);
    }

    /// <summary>An order that does not say how it was priced, or lacks the amount, has no invoice amount.</summary>
    [Fact]
    public void InvoiceAmountMinor_UnknownPricingOrNoAmount_IsNull()
    {
        Assert.Null(Order(2500, 2500, null).InvoiceAmountMinor);
        Assert.Null(Order(null, 2500, true).InvoiceAmountMinor);
        Assert.Null(Order(3000, null, false).InvoiceAmountMinor);
    }
}
