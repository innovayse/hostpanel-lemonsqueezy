using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// What the configured mode points at: the mode, the store of that mode and the currency the plugin charges in. Every
/// answer and every delivery is checked against it before the plugin acts on it.
/// </summary>
/// <param name="Mode">The mode.</param>
/// <param name="StoreId">The id of the store of the mode.</param>
/// <param name="Currency">The one currency the plugin charges in.</param>
internal sealed record LemonSqueezyEnvironment(LemonSqueezyMode Mode, long StoreId, LemonSqueezyCurrency Currency);
