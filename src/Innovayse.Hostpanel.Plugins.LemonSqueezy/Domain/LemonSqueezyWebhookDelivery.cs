namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// What the plugin reads from the body of a webhook: only the members it uses, exactly as sent. Nothing in it is
/// believed before the signature has been checked, and nothing in it decides whether a payment is paid.
/// </summary>
/// <param name="EventName">The event name from <c>meta.event_name</c>, or <see langword="null"/>.</param>
/// <param name="TestMode">The test mode flag of the delivery, or <see langword="null"/> when none was sent.</param>
/// <param name="DataType">The resource type from <c>data.type</c>, or <see langword="null"/>.</param>
/// <param name="OrderId">The id of the order from <c>data.id</c>, or <see langword="null"/>.</param>
/// <param name="StoreId">The id of the store the order belongs to, or <see langword="null"/>.</param>
/// <param name="Status">The status word of the order exactly as sent, or <see langword="null"/>.</param>
/// <param name="OrderNumber">
/// The host's order number from <c>meta.custom_data</c>, or <see langword="null"/> when the order was not made through
/// a checkout of this plugin.
/// </param>
internal sealed record LemonSqueezyWebhookDelivery(
    string? EventName,
    bool? TestMode,
    string? DataType,
    string? OrderId,
    long? StoreId,
    string? Status,
    string? OrderNumber);
