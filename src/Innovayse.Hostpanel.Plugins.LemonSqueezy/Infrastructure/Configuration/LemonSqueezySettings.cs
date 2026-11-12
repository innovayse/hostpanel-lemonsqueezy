using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Configuration;

/// <summary>
/// Reads and checks the saved settings of the plugin. Every read goes through the one delegate the host's configuration
/// answers, trims the value, and turns a missing or malformed setting into a refusal that names the setting and never
/// repeats the value it holds.
/// </summary>
internal sealed class LemonSqueezySettings
{
    /// <summary>The currency used until an administrator picks another.</summary>
    private const string DefaultCurrency = "USD";

    /// <summary>Answers the raw value of a setting key, or <see langword="null"/> when it is not stored.</summary>
    private readonly Func<string, string?> _read;

    /// <summary>Initializes the reader.</summary>
    /// <param name="read">
    /// Answers the raw value of a setting key, or <see langword="null"/> when it is not stored.
    /// </param>
    public LemonSqueezySettings(Func<string, string?> read)
    {
        _read = read;
    }

    /// <summary>
    /// Reads the <c>mode</c> setting; an empty one means test mode, so a half-configured plugin moves no real money.
    /// </summary>
    /// <returns>The mode.</returns>
    /// <exception cref="LemonSqueezyRejectedException">The setting holds something other than a mode name.</exception>
    public LemonSqueezyMode Mode()
    {
        var raw = Optional(LemonSqueezyConfigKeys.Mode);
        if (raw is null)
        {
            return LemonSqueezyMode.Test;
        }

        return LemonSqueezyModes.Read(raw)
            ?? throw Rejected(LemonSqueezyRejection.SettingInvalid, LemonSqueezyConfigKeys.Mode);
    }

    /// <summary>Reads the <c>currency</c> setting, defaulting to US dollars.</summary>
    /// <returns>The currency.</returns>
    /// <exception cref="LemonSqueezyRejectedException">
    /// The setting names a currency the plugin does not charge in.
    /// </exception>
    public LemonSqueezyCurrency Currency()
    {
        return LemonSqueezyCurrencies.FromAlpha(Optional(LemonSqueezyConfigKeys.Currency) ?? DefaultCurrency)
            ?? throw Rejected(LemonSqueezyRejection.SettingInvalid, LemonSqueezyConfigKeys.Currency);
    }

    /// <summary>Reads the store and the currency of the configured mode.</summary>
    /// <returns>The environment every answer and every delivery is checked against.</returns>
    /// <exception cref="LemonSqueezyRejectedException">A setting is missing or unusable.</exception>
    public LemonSqueezyEnvironment ConfiguredEnvironment()
    {
        var mode = Mode();
        return new LemonSqueezyEnvironment(mode, StoreId(mode), Currency());
    }

    /// <summary>
    /// Reads the environment, or answers <see langword="null"/> when a setting it needs is missing or unusable. The
    /// webhook uses it, because a delivery to a plugin that is not set up is answered, not raised.
    /// </summary>
    /// <returns>The environment, or <see langword="null"/>.</returns>
    public LemonSqueezyEnvironment? TryEnvironment()
    {
        try
        {
            return ConfiguredEnvironment();
        }
        catch (LemonSqueezyRejectedException)
        {
            return null;
        }
    }

    /// <summary>Reads the store id of a mode.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The store id.</returns>
    /// <exception cref="LemonSqueezyRejectedException">
    /// The setting is missing or is not a positive whole number.
    /// </exception>
    public long StoreId(LemonSqueezyMode mode)
    {
        return Number(mode == LemonSqueezyMode.Test
            ? LemonSqueezyConfigKeys.TestStoreId
            : LemonSqueezyConfigKeys.LiveStoreId);
    }

    /// <summary>Reads the variant id of a mode.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The variant id.</returns>
    /// <exception cref="LemonSqueezyRejectedException">
    /// The setting is missing or is not a positive whole number.
    /// </exception>
    public long VariantId(LemonSqueezyMode mode)
    {
        return Number(mode == LemonSqueezyMode.Test
            ? LemonSqueezyConfigKeys.TestVariantId
            : LemonSqueezyConfigKeys.LiveVariantId);
    }

    /// <summary>
    /// Reads the API key of a mode and checks that it can be sent and differs from the other mode's. The message names
    /// the setting and never the key.
    /// </summary>
    /// <param name="mode">The mode whose key is wanted.</param>
    /// <returns>The trimmed key.</returns>
    /// <exception cref="LemonSqueezyRejectedException">
    /// The key is missing, cannot be sent, or is the same as the other mode's key.
    /// </exception>
    public string ApiKey(LemonSqueezyMode mode)
    {
        var setting = ApiKeySetting(mode);
        var key = Optional(setting) ?? throw Rejected(LemonSqueezyRejection.SettingMissing, setting);
        if (!LemonSqueezyApiKeys.IsWellFormed(key))
        {
            throw Rejected(LemonSqueezyRejection.SettingInvalid, setting);
        }

        if (string.Equals(Optional(ApiKeySetting(LemonSqueezyModes.Other(mode))), key, StringComparison.Ordinal))
        {
            // A key carries no marker of its mode, so the one thing that can be checked before a call is that the two
            // modes are not given the same key.
            throw Rejected(LemonSqueezyRejection.SameKeyForBothModes, setting);
        }

        return key;
    }

    /// <summary>
    /// Tells whether a client for a mode can be built: its key is saved, can be sent and differs from the other
    /// mode's. A mode that is not usable is simply not there to ask, so a setting of the mode that is not in use never
    /// makes a call for the mode in use fail.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns><see langword="true"/> when a client for the mode can be built.</returns>
    public bool CanBuildClient(LemonSqueezyMode mode)
    {
        try
        {
            ApiKey(mode);
            return true;
        }
        catch (LemonSqueezyRejectedException)
        {
            return false;
        }
    }

    /// <summary>Reads the signing secret of the webhook.</summary>
    /// <returns>The trimmed secret, or <see langword="null"/> when none is saved.</returns>
    public string? WebhookSecret()
    {
        return Optional(LemonSqueezyConfigKeys.WebhookSecret);
    }

    /// <summary>Gets the key of the API key setting of a mode.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The setting key.</returns>
    private static string ApiKeySetting(LemonSqueezyMode mode)
    {
        return mode == LemonSqueezyMode.Test ? LemonSqueezyConfigKeys.TestApiKey : LemonSqueezyConfigKeys.LiveApiKey;
    }

    /// <summary>Builds the refusal of a setting.</summary>
    /// <param name="rejection">Why the setting is refused.</param>
    /// <param name="setting">The setting key.</param>
    /// <returns>The exception to throw.</returns>
    private static LemonSqueezyRejectedException Rejected(LemonSqueezyRejection rejection, string setting)
    {
        return new LemonSqueezyRejectedException(rejection, setting);
    }

    /// <summary>Reads a setting that holds a positive whole number.</summary>
    /// <param name="setting">The setting key.</param>
    /// <returns>The number.</returns>
    /// <exception cref="LemonSqueezyRejectedException">
    /// The setting is missing or is not a positive whole number.
    /// </exception>
    private long Number(string setting)
    {
        var raw = Optional(setting) ?? throw Rejected(LemonSqueezyRejection.SettingMissing, setting);
        return LemonSqueezyIdentifiers.ReadNumber(raw)
            ?? throw Rejected(LemonSqueezyRejection.SettingInvalid, setting);
    }

    /// <summary>Reads a setting, without the spaces a pasted value often carries.</summary>
    /// <param name="setting">The setting key.</param>
    /// <returns>The trimmed value, or <see langword="null"/> when the setting is empty.</returns>
    private string? Optional(string setting)
    {
        var value = _read(setting)?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }
}
