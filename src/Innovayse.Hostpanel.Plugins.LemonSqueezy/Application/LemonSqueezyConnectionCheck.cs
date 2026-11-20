using System.Globalization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Lifecycle;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Application;

/// <summary>
/// The check behind the admin's Test Connection button. It makes two real authenticated reads, of the configured store
/// and of the configured variant, so a key of the other mode, a store or a variant that does not exist and a store in
/// another currency than the setting all show as unavailable. It also reads how full the plugin's own store is, because
/// the host caps it and every paid order uses one key. The detail it reports names no key and no text from Lemon
/// Squeezy: a failed call is reported through the message of its typed exception, which is free of both.
/// </summary>
internal sealed class LemonSqueezyConnectionCheck
{
    /// <summary>
    /// The share of the host's key cap, in percent, from which the check reports the plugin as degraded, so an
    /// administrator hears of a full store before orders start to fail.
    /// </summary>
    public const int WarnAtPercent = 80;

    /// <summary>The number of percent in the whole.</summary>
    private const int WholePercent = 100;

    /// <summary>The calls to Lemon Squeezy.</summary>
    private readonly ILemonSqueezyApi _api;

    /// <summary>The store, mode and currency of the configured mode.</summary>
    private readonly LemonSqueezyEnvironment _environment;

    /// <summary>The id of the variant of the mode that checkouts are created on.</summary>
    private readonly long _variantId;

    /// <summary>The orders the webhook recorded, whose number of keys is read.</summary>
    private readonly LemonSqueezyOrderStore _orders;

    /// <summary>Initializes the check.</summary>
    /// <param name="api">The calls to Lemon Squeezy.</param>
    /// <param name="environment">The store, mode and currency of the configured mode.</param>
    /// <param name="variantId">The id of the variant of the mode that checkouts are created on.</param>
    /// <param name="orders">The orders the webhook recorded.</param>
    public LemonSqueezyConnectionCheck(
        ILemonSqueezyApi api, LemonSqueezyEnvironment environment, long variantId, LemonSqueezyOrderStore orders)
    {
        _api = api;
        _environment = environment;
        _variantId = variantId;
        _orders = orders;
    }

    /// <summary>Gets the number of keys from which the check reports the plugin store as nearly full.</summary>
    public static int WarnAtKeys => PluginStoreLimits.MaxKeys * WarnAtPercent / WholePercent;

    /// <summary>Runs the check.</summary>
    /// <param name="ct">Cancellation token; cancelled when the host stops waiting for the answer.</param>
    /// <returns>
    /// Unavailable when Lemon Squeezy cannot be asked or does not know the store or the variant, or the store charges in
    /// another currency; degraded when the plugin store is at or above <see cref="WarnAtPercent"/> percent of its cap;
    /// otherwise healthy.
    /// </returns>
    public async Task<PluginStatusReport> CheckAsync(CancellationToken ct)
    {
        var mode = LemonSqueezyModes.NameOf(_environment.Mode);
        try
        {
            var storeId = _environment.StoreId.ToString(CultureInfo.InvariantCulture);
            var store = await _api.GetStoreAsync(storeId, ct);
            if (store is null || !store.IsFor(storeId))
            {
                return Unavailable($"Lemon Squeezy does not know the store of {mode} mode for this API key.");
            }

            if (!string.Equals(store.Currency, _environment.Currency.Alpha, StringComparison.Ordinal))
            {
                return Unavailable(
                    $"The store of {mode} mode does not charge in the currency set in the plugin, so no payment "
                    + "would be counted as paid.");
            }

            var variantId = _variantId.ToString(CultureInfo.InvariantCulture);
            var variant = await _api.GetVariantAsync(variantId, ct);
            if (variant is null || !variant.IsFor(variantId))
            {
                return Unavailable($"Lemon Squeezy does not know the variant of {mode} mode for this API key.");
            }
        }
        catch (LemonSqueezyCallException ex)
        {
            return Unavailable($"Lemon Squeezy could not be asked: {ex.Message}");
        }

        return await ReportStoreUseAsync(mode, ct);
    }

    /// <summary>Builds the report of a check that failed.</summary>
    /// <param name="detail">The sentence for the administrator.</param>
    /// <returns>An unavailable report.</returns>
    private static PluginStatusReport Unavailable(string detail)
    {
        return new PluginStatusReport(PluginHealth.Unavailable, detail);
    }

    /// <summary>Builds the report of a connection that works, with a warning when the plugin store is nearly full.</summary>
    /// <param name="mode">The name of the mode.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A degraded report at the warning level, otherwise a healthy one.</returns>
    private async Task<PluginStatusReport> ReportStoreUseAsync(string mode, CancellationToken ct)
    {
        var accepted = $"Lemon Squeezy accepted the API key, the store and the variant of {mode} mode.";
        var keys = await _orders.CountAsync(ct);
        if (keys is null)
        {
            return new PluginStatusReport(
                PluginHealth.Healthy,
                accepted + " This host cannot list the plugin store, so the number of orders kept in it is not known.");
        }

        if (keys >= WarnAtKeys)
        {
            return new PluginStatusReport(
                PluginHealth.Degraded,
                $"{accepted} The plugin store holds {keys} of the {PluginStoreLimits.MaxKeys} keys the host allows, one "
                + "for each paid order. When it is full no new order can be recorded and payers who paid are declined.");
        }

        return new PluginStatusReport(
            PluginHealth.Healthy,
            $"{accepted} The plugin store holds {keys} of the {PluginStoreLimits.MaxKeys} keys the host allows.");
    }
}
