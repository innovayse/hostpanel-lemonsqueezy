namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>The ways a request to the fake Lemon Squeezy is interrupted before it is answered.</summary>
internal static class FakeInterruptions
{
    /// <summary>The text of the exception a broken connection raises; tests assert it never leaks.</summary>
    public const string ConnectionDetail = "SECRET-CONNECTION-DETAIL";

    /// <summary>Gets an interruption that fails the way a broken connection does.</summary>
    public static Func<CancellationToken, Task> Transport => _ => Task.FromException(
        new HttpRequestException(ConnectionDetail));

    /// <summary>Gets an interruption that breaks the stream while the answer is read.</summary>
    public static Func<CancellationToken, Task> BrokenStream => _ => Task.FromException(
        new IOException(ConnectionDetail));

    /// <summary>
    /// Gets an interruption that never answers, as a silent server does; it ends only when the request is cancelled,
    /// which the clock of the client does after the timeout.
    /// </summary>
    public static Func<CancellationToken, Task> Silence => ct => Task.Delay(Timeout.InfiniteTimeSpan, ct);
}
