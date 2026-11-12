namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

/// <summary>One currency a Lemon Squeezy store can charge in.</summary>
/// <param name="Alpha">The alphabetic ISO 4217 code Lemon Squeezy uses, for example <c>USD</c>.</param>
/// <param name="Numeric">The ISO 4217 numeric code the host uses, for example <c>840</c>.</param>
internal sealed record LemonSqueezyCurrency(string Alpha, string Numeric);
