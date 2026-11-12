using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// The plugin refused to go on: a setting cannot be used, or acting on an answer would send the payer to an address
/// that is not Lemon Squeezy's, or move money that was not verified. It is the plugin's own decision, not a failure of
/// a call. The message names the reason and, for a setting, the setting key, and nothing else: no value of a setting
/// and no text from a response.
/// </summary>
internal sealed class LemonSqueezyRejectedException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="rejection">Why the plugin refused.</param>
    /// <param name="setting">
    /// The key of the setting the refusal is about, or <see langword="null"/> when it is about no setting.
    /// </param>
    public LemonSqueezyRejectedException(LemonSqueezyRejection rejection, string? setting = null)
        : base(BuildMessage(rejection, setting))
    {
        Rejection = rejection;
        Setting = setting;
    }

    /// <summary>Gets why the plugin refused.</summary>
    public LemonSqueezyRejection Rejection { get; }

    /// <summary>Gets the key of the setting the refusal is about, or <see langword="null"/>.</summary>
    public string? Setting { get; }

    /// <summary>Builds the message from the parts that are safe to show.</summary>
    /// <param name="rejection">Why the plugin refused.</param>
    /// <param name="setting">The setting key, or <see langword="null"/>.</param>
    /// <returns>The message.</returns>
    private static string BuildMessage(LemonSqueezyRejection rejection, string? setting)
    {
        return setting is null
            ? $"Lemon Squeezy refused: {rejection}."
            : $"Lemon Squeezy refused: {rejection} ({setting}).";
    }
}
