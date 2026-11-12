using System.Text.Json;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure;

/// <summary>Reads the body of a webhook delivery into the members the plugin uses.</summary>
internal sealed class LemonSqueezyWebhookReader : ILemonSqueezyWebhookReader
{
    /// <inheritdoc/>
    public LemonSqueezyWebhookDelivery? Read(ReadOnlySpan<byte> body)
    {
        LemonSqueezyWebhookWire? wire;
        try
        {
            wire = JsonSerializer.Deserialize<LemonSqueezyWebhookWire>(body, LemonSqueezyJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }

        if (wire is null)
        {
            return null;
        }

        var attributes = wire.Data?.Attributes;
        return new LemonSqueezyWebhookDelivery(
            wire.Meta?.EventName,
            wire.Meta?.TestMode ?? attributes?.TestMode ?? attributes?.FirstOrderItem?.TestMode,
            wire.Data?.Type,
            wire.Data?.Id,
            attributes?.StoreId,
            attributes?.Status,
            LemonSqueezyCustomData.OrderNumber(wire.Meta?.CustomData));
    }
}
