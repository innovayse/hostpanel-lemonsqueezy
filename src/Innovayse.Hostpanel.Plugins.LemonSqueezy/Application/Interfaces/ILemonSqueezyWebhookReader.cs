using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;

/// <summary>
/// Reads the body of a webhook. The application layer depends on this port, never on the JSON library.
/// </summary>
internal interface ILemonSqueezyWebhookReader
{
    /// <summary>
    /// Reads the members of a delivery the plugin uses. Nothing it returns has been believed yet: the signature is
    /// checked before this is called, and the delivery is checked against the configured store and mode after.
    /// </summary>
    /// <param name="body">The raw request body.</param>
    /// <returns>The delivery, or <see langword="null"/> when the body is not the JSON object a delivery is.</returns>
    LemonSqueezyWebhookDelivery? Read(ReadOnlySpan<byte> body);
}
