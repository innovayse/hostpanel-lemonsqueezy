using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>
/// One error of a failure answer. The <c>detail</c> member is deliberately not read, because it is free text that can
/// repeat what was sent.
/// </summary>
/// <param name="Title">The short title, for example <c>Unauthorized</c>.</param>
/// <param name="Source">Where in the request the problem is.</param>
internal sealed record LemonSqueezyErrorWire(
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("source")] LemonSqueezyErrorSourceWire? Source = null);
