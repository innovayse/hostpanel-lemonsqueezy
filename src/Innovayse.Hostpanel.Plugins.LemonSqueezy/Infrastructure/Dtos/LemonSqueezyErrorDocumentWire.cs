using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;

/// <summary>The body of a failure answer: a JSON:API list of errors.</summary>
/// <param name="Errors">The errors.</param>
internal sealed record LemonSqueezyErrorDocumentWire(
    [property: JsonPropertyName("errors")] IReadOnlyList<LemonSqueezyErrorWire?>? Errors);
