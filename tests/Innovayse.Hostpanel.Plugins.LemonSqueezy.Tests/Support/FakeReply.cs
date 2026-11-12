using System.Net;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>One canned answer of the fake Lemon Squeezy.</summary>
/// <param name="Status">The HTTP status to answer.</param>
/// <param name="Body">The JSON body to answer.</param>
/// <param name="Interruption">
/// What happens to the request before it is answered, or <see langword="null"/> for nothing. It throws to fail the
/// request, as a broken network does, or waits for the cancellation of the request, as a silent server does.
/// </param>
/// <param name="FinalUri">
/// The address the answer says it came from, as after a redirect, or <see langword="null"/> for the address that was
/// called.
/// </param>
/// <param name="AnnouncesLength">
/// Whether the answer announces the length of its body; <see langword="false"/> answers like a chunked body.
/// </param>
/// <param name="KnowsItsRequest">
/// Whether the answer says which request it answers; <see langword="false"/> leaves that out.
/// </param>
/// <param name="Content">
/// A body to answer instead of the text of <paramref name="Body"/>, or <see langword="null"/> to answer the text.
/// </param>
internal sealed record FakeReply(
    HttpStatusCode Status,
    string Body,
    Func<CancellationToken, Task>? Interruption = null,
    Uri? FinalUri = null,
    bool AnnouncesLength = true,
    bool KnowsItsRequest = true,
    HttpContent? Content = null);
