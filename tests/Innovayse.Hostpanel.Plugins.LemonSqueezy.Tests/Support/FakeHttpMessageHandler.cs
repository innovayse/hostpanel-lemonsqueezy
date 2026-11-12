using System.Net;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>
/// The fake Lemon Squeezy: answers canned JSON per method and path and records every request. A route with several
/// replies answers them in order and repeats the last one; a request to a route nobody set up fails the test loudly.
/// </summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    /// <summary>The queued replies per <c>METHOD path</c> route, optionally specific to one API key.</summary>
    private readonly Dictionary<string, Queue<FakeReply>> _routes = new();

    /// <summary>Gets every request received, in order.</summary>
    public List<RecordedRequest> Requests { get; } = new();

    /// <summary>Sets up the reply a route gives; later calls for the same route add to its sequence.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="status">The status to answer.</param>
    /// <param name="body">The JSON body to answer.</param>
    /// <param name="apiKey">
    /// The key the reply is for; <see langword="null"/> answers a call made with any key.
    /// </param>
    public void Reply(HttpMethod method, string path, HttpStatusCode status, string body, string? apiKey = null)
    {
        Enqueue(method, path, apiKey, new FakeReply(status, body));
    }

    /// <summary>
    /// Sets up a route with a reply that is more than a status and a body, such as one from another host.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="reply">The reply.</param>
    public void ReplyWith(HttpMethod method, string path, FakeReply reply)
    {
        Enqueue(method, path, null, reply);
    }

    /// <summary>
    /// Sets up a route whose request is interrupted before it is answered: it fails or waits, as the interruption says.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="interruption">
    /// What happens to the request; it throws to fail the request or waits for its cancellation.
    /// </param>
    public void Interrupt(HttpMethod method, string path, Func<CancellationToken, Task> interruption)
    {
        Enqueue(method, path, null, new FakeReply(HttpStatusCode.OK, string.Empty, interruption));
    }

    /// <summary>Counts the requests received on a route.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route.</param>
    /// <returns>How many requests came.</returns>
    public int Count(HttpMethod method, string path)
    {
        return Requests.Count(r => r.Method == method && r.Path == path);
    }

    /// <summary>Answers a request from the canned routes and records it.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The canned response.</returns>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri
            ?? throw new InvalidOperationException("A request reached the fake Lemon Squeezy without an address.");
        var contentHeaders = request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>();
        var headers = request.Headers.Concat(contentHeaders)
            .ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(request.Method, uri.Host, uri.AbsolutePath, headers, body));

        headers.TryGetValue("Authorization", out var authorization);
        var key = RouteKey(request.Method, uri.AbsolutePath, authorization);
        var anyKey = RouteKey(request.Method, uri.AbsolutePath, null);
        if (!_routes.TryGetValue(key, out var queue) && !_routes.TryGetValue(anyKey, out queue))
        {
            throw new InvalidOperationException($"The fake Lemon Squeezy has no reply for {key}.");
        }

        var reply = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
        if (reply.Interruption is not null)
        {
            await reply.Interruption(cancellationToken);
        }

        var content = reply.Content
            ?? (reply.AnnouncesLength
                ? (HttpContent)new StringContent(reply.Body, Encoding.UTF8, "application/vnd.api+json")
                : new UnsizedContent(reply.Body));
        return new HttpResponseMessage(reply.Status)
        {
            Content = content,

            // The client of the host fills in the request an answer belongs to; a fake has to do the same.
            RequestMessage = reply.KnowsItsRequest
                ? new HttpRequestMessage(request.Method, reply.FinalUri ?? uri)
                : null,
        };
    }

    /// <summary>Adds a reply to the sequence of a route.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route.</param>
    /// <param name="apiKey">The key the reply is for, or <see langword="null"/> for any.</param>
    /// <param name="reply">The reply.</param>
    private void Enqueue(HttpMethod method, string path, string? apiKey, FakeReply reply)
    {
        var key = RouteKey(method, path, apiKey is null ? null : "Bearer " + apiKey);
        if (!_routes.TryGetValue(key, out var queue))
        {
            queue = new Queue<FakeReply>();
            _routes[key] = queue;
        }

        queue.Enqueue(reply);
    }

    /// <summary>Builds the key a route is stored under.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The absolute path.</param>
    /// <param name="authorization">
    /// The <c>Authorization</c> header value the route is specific to, or <see langword="null"/> for any.
    /// </param>
    /// <returns>The key.</returns>
    private static string RouteKey(HttpMethod method, string path, string? authorization)
    {
        return authorization is null ? $"{method} {path}" : $"{method} {path} {authorization}";
    }
}
