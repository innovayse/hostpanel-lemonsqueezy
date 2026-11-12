namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

/// <summary>How far the search for the order of a checkout got. Values start at 1.</summary>
internal enum LemonSqueezyLocationKind
{
    /// <summary>Lemon Squeezy does not know the checkout.</summary>
    Unknown = 1,

    /// <summary>
    /// Lemon Squeezy answered, but not with the checkout that was asked for, or with one of another store or mode, or
    /// one that carries no order number of the host.
    /// </summary>
    Mismatch = 2,

    /// <summary>The checkout is the one asked for; the order is known when the location names it.</summary>
    Located = 3,
}
