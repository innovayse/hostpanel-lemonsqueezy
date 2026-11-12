namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Exceptions.Enums;

/// <summary>
/// Why a call to Lemon Squeezy failed, so a caller and a test can tell the failures apart without reading a message.
/// Values start at 1 and a number is never reused for another kind.
/// </summary>
internal enum LemonSqueezyFailureKind
{
    /// <summary>
    /// Lemon Squeezy refused the call: a client error other than a missing resource, a rate limit or a key that may
    /// not do it.
    /// </summary>
    Refused = 1,

    /// <summary>Lemon Squeezy answered that the resource does not exist (HTTP 404).</summary>
    NotFound = 2,

    /// <summary>
    /// Lemon Squeezy answered that too many calls were made (HTTP 429); the call may be repeated later.
    /// </summary>
    RateLimited = 3,

    /// <summary>Lemon Squeezy failed to serve the call (HTTP 5xx); the call may be repeated later.</summary>
    ServerError = 4,

    /// <summary>Lemon Squeezy did not answer in time.</summary>
    Timeout = 5,

    /// <summary>Lemon Squeezy could not be reached, or the connection broke while the answer was read.</summary>
    Transport = 6,

    /// <summary>Lemon Squeezy answered, but the body is not the JSON document the call promises.</summary>
    Unreadable = 7,

    /// <summary>Lemon Squeezy answered with a body longer than the client reads.</summary>
    TooLarge = 8,

    /// <summary>The answer came from another address than the one that was called, as after a redirect.</summary>
    RedirectedAway = 9,

    /// <summary>The key was not accepted or may not do this (HTTP 401 or 403); the settings need attention.</summary>
    Unauthorized = 10,
}
