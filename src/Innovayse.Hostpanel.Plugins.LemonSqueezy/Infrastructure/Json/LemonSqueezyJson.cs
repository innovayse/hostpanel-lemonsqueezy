using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Json;

/// <summary>
/// The one set of JSON options of the plugin. They are the plain defaults: property names are matched exactly as the
/// wire records spell them, with no web conventions such as case insensitivity or number strings.
/// </summary>
internal static class LemonSqueezyJson
{
    /// <summary>The options every body is written and read with.</summary>
    public static readonly JsonSerializerOptions Options = new();
}
