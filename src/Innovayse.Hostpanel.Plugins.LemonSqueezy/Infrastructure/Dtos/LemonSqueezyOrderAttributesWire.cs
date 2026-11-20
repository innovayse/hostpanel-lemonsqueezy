using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The attributes of an order as the API returns them.</summary>
/// <param name="StoreId">The id of the store, or <see langword="null"/> when absent or not a whole number.</param>
/// <param name="Currency">The currency code, for example <c>USD</c>.</param>
/// <param name="Total">The total in cents, or <see langword="null"/> when absent or not a whole number.</param>
/// <param name="RefundedAmount">
/// The refunded amount in cents, or <see langword="null"/> when absent or not a whole number.
/// </param>
/// <param name="Status">The status word, for example <c>paid</c>.</param>
/// <param name="TestMode">Whether the order belongs to test mode.</param>
/// <param name="Subtotal">
/// The subtotal in cents, before tax, or <see langword="null"/> when absent or not a whole number.
/// </param>
/// <param name="TaxInclusive">Whether the order was priced with the tax inside the price.</param>
internal sealed record LemonSqueezyOrderAttributesWire(
    [property: JsonPropertyName("store_id")]
    [property: JsonConverter(typeof(LemonSqueezyExactIntegerConverter))]
    long? StoreId = null,
    [property: JsonPropertyName("currency")] string? Currency = null,
    [property: JsonPropertyName("total")]
    [property: JsonConverter(typeof(LemonSqueezyExactIntegerConverter))]
    long? Total = null,
    [property: JsonPropertyName("refunded_amount")]
    [property: JsonConverter(typeof(LemonSqueezyExactIntegerConverter))]
    long? RefundedAmount = null,
    [property: JsonPropertyName("status")] string? Status = null,
    [property: JsonPropertyName("test_mode")] bool? TestMode = null,
    [property: JsonPropertyName("subtotal")]
    [property: JsonConverter(typeof(LemonSqueezyExactIntegerConverter))]
    long? Subtotal = null,
    [property: JsonPropertyName("tax_inclusive")] bool? TaxInclusive = null)
{
    /// <summary>Converts the wire attributes into the plugin order.</summary>
    /// <param name="id">The id of the resource that carried the attributes.</param>
    /// <returns>The order.</returns>
    public LemonSqueezyOrder ToDomain(string? id)
    {
        return new LemonSqueezyOrder(
            id, StoreId, Status, Currency, Total, RefundedAmount, TestMode, Subtotal, TaxInclusive);
    }
}
