namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

/// <summary>
/// Which Lemon Squeezy mode the plugin works in, the <c>mode</c> setting. Test mode and live mode keep separate API
/// keys, stores and variants, and every checkout and order carries a flag that says which one it belongs to. Values
/// start at 1; 0 is not a mode.
/// </summary>
internal enum LemonSqueezyMode
{
    /// <summary>Test mode: orders are simulated and no real money moves.</summary>
    Test = 1,

    /// <summary>Live mode: orders are real and money moves.</summary>
    Live = 2,
}
