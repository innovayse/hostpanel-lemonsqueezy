using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>Knows the two modes by name and which one is the other, in one place.</summary>
internal static class LemonSqueezyModes
{
    /// <summary>The <c>mode</c> setting value that selects test mode.</summary>
    public const string TestName = "test";

    /// <summary>The <c>mode</c> setting value that selects live mode.</summary>
    public const string LiveName = "live";

    /// <summary>Gets the name of a mode as the <c>mode</c> setting writes it.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The name.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public static string NameOf(LemonSqueezyMode mode)
    {
        return mode switch
        {
            LemonSqueezyMode.Test => TestName,
            LemonSqueezyMode.Live => LiveName,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown Lemon Squeezy mode."),
        };
    }

    /// <summary>
    /// Reads the name of a mode. The match is exact and case sensitive, so a value with another case or with spaces
    /// around it is not a mode.
    /// </summary>
    /// <param name="name">The name as saved; may be <see langword="null"/>.</param>
    /// <returns>The mode, or <see langword="null"/> when the name is not exactly the name of a mode.</returns>
    public static LemonSqueezyMode? Read(string? name)
    {
        return name switch
        {
            TestName => LemonSqueezyMode.Test,
            LiveName => LemonSqueezyMode.Live,
            _ => null,
        };
    }

    /// <summary>Gets the other mode than the given one.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>Live for test, test for live.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public static LemonSqueezyMode Other(LemonSqueezyMode mode)
    {
        return mode switch
        {
            LemonSqueezyMode.Test => LemonSqueezyMode.Live,
            LemonSqueezyMode.Live => LemonSqueezyMode.Test,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown Lemon Squeezy mode."),
        };
    }

    /// <summary>
    /// Gets the value of the <c>test_mode</c> flag that Lemon Squeezy puts on a checkout or an order of a mode.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns><see langword="true"/> for test mode, <see langword="false"/> for live mode.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public static bool TestFlag(LemonSqueezyMode mode)
    {
        return mode switch
        {
            LemonSqueezyMode.Test => true,
            LemonSqueezyMode.Live => false,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown Lemon Squeezy mode."),
        };
    }
}
