namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>
/// The bounds of an amount in cents. The documentation says an amount is a positive integer and states no upper bound,
/// so the plugin sets its own, the largest 32-bit integer, and never sends or believes an amount beyond it.
/// </summary>
internal static class LemonSqueezyAmounts
{
    /// <summary>The largest amount in cents the plugin sends or believes.</summary>
    public const long MaxMinor = int.MaxValue;

    /// <summary>Tells whether an amount is a positive number of cents within the bound.</summary>
    /// <param name="amountMinor">The amount in cents; may be <see langword="null"/> when it was not reported.</param>
    /// <returns><see langword="true"/> when the amount is above zero and not above <see cref="MaxMinor"/>.</returns>
    public static bool IsPositive(long? amountMinor)
    {
        return amountMinor is > 0 and <= MaxMinor;
    }

    /// <summary>Tells whether an amount is zero or a positive number of cents within the bound.</summary>
    /// <param name="amountMinor">The amount in cents; may be <see langword="null"/> when it was not reported.</param>
    /// <returns>
    /// <see langword="true"/> when the amount is not below zero and not above <see cref="MaxMinor"/>.
    /// </returns>
    public static bool IsNotNegative(long? amountMinor)
    {
        return amountMinor is >= 0 and <= MaxMinor;
    }
}
