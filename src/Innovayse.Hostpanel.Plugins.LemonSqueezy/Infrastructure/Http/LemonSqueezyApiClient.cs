using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Exceptions.Enums;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Json;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Http;

/// <summary>
/// Low-level HTTP client for the Lemon Squeezy API calls this plugin uses: checkouts, orders and refunds. It turns
/// every failure into a <see cref="LemonSqueezyApiException"/> and never logs or reports the API key or a response
/// body. An answer is read only up to <see cref="MaxResponseBytes"/>, and only when it comes from the API host.
/// </summary>
internal sealed class LemonSqueezyApiClient : ILemonSqueezyApi
{
    /// <summary>
    /// The most bytes of an answer the client reads, for a success and for a failure alike; the answers it expects are
    /// a few kilobytes at most.
    /// </summary>
    public const int MaxResponseBytes = 1024 * 1024;

    /// <summary>How many bytes of an answer are read in one step.</summary>
    private const int ReadChunkBytes = 8192;

    /// <summary>The scheme the API key is sent under.</summary>
    private const string BearerScheme = "Bearer";

    /// <summary>The media type of every request body and answer: JSON:API.</summary>
    private const string JsonApiMediaType = "application/vnd.api+json";

    /// <summary>The longest one call to Lemon Squeezy may take before it counts as a timeout.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The client error statuses the Lemon Squeezy error reference documents as a refusal of a request: 400 bad
    /// request, 405 method not allowed and 422 unprocessable. Only these prove the request had no effect; any other
    /// 4xx is an unexpected status, which proves nothing.
    /// </summary>
    private static readonly HashSet<HttpStatusCode> RefusalStatuses =
    [
        HttpStatusCode.BadRequest,
        HttpStatusCode.MethodNotAllowed,
        HttpStatusCode.UnprocessableEntity,
    ];

    /// <summary>HTTP client used for every call to Lemon Squeezy.</summary>
    private readonly HttpClient _http;

    /// <summary>The API key every call is authorised with; never written to a log or an exception message.</summary>
    private readonly string _apiKey;

    /// <summary>Structured logger; the key and bodies are never logged.</summary>
    private readonly ILogger _logger;

    /// <summary>The clock the request timeout runs on, so a test can drive it.</summary>
    private readonly TimeProvider _time;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">HTTP client used for every call.</param>
    /// <param name="apiKey">The Lemon Squeezy API key of the mode.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="time">The clock the request timeout runs on.</param>
    public LemonSqueezyApiClient(HttpClient http, string apiKey, ILogger logger, TimeProvider time)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        _http = http;
        _apiKey = apiKey;
        _logger = logger;
        _time = time;
    }

    /// <inheritdoc/>
    /// <exception cref="LemonSqueezyApiException">Lemon Squeezy refused the call or could not be reached.</exception>
    public async Task<LemonSqueezyCheckout> CreateCheckoutAsync(LemonSqueezyCheckoutOrder order, CancellationToken ct)
    {
        var body = LemonSqueezyRequests.CreateCheckout(order);
        var text = await SendAsync(
            HttpMethod.Post, LemonSqueezyEndpoints.Checkouts, LemonSqueezyOperations.CreateCheckout, body, ct);
        var resource = Read<LemonSqueezyCheckoutAttributesWire>(
            text, LemonSqueezyRequests.CheckoutsType, LemonSqueezyOperations.CreateCheckout);
        return resource.Attributes?.ToDomain(resource.Id) ?? throw Unreadable(LemonSqueezyOperations.CreateCheckout);
    }

    /// <inheritdoc/>
    /// <exception cref="LemonSqueezyApiException">Lemon Squeezy refused the call or could not be reached.</exception>
    public async Task<LemonSqueezyCheckout?> GetCheckoutAsync(string checkoutId, CancellationToken ct)
    {
        const string operation = LemonSqueezyOperations.GetCheckout;
        try
        {
            var path = LemonSqueezyEndpoints.Checkout(checkoutId);
            var text = await SendAsync(HttpMethod.Get, path, operation, null, ct);
            var resource = Read<LemonSqueezyCheckoutAttributesWire>(
                text, LemonSqueezyRequests.CheckoutsType, operation);
            return resource.Attributes?.ToDomain(resource.Id) ?? throw Unreadable(operation);
        }
        catch (LemonSqueezyApiException ex) when (ex.Kind == LemonSqueezyFailureKind.NotFound)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="LemonSqueezyApiException">Lemon Squeezy refused the call or could not be reached.</exception>
    public async Task<LemonSqueezyOrder?> GetOrderAsync(string orderId, CancellationToken ct)
    {
        const string operation = LemonSqueezyOperations.GetOrder;
        try
        {
            var text = await SendAsync(HttpMethod.Get, LemonSqueezyEndpoints.Order(orderId), operation, null, ct);
            var resource = Read<LemonSqueezyOrderAttributesWire>(text, LemonSqueezyRequests.OrdersType, operation);
            return resource.Attributes?.ToDomain(resource.Id) ?? throw Unreadable(operation);
        }
        catch (LemonSqueezyApiException ex) when (ex.Kind == LemonSqueezyFailureKind.NotFound)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="LemonSqueezyApiException">Lemon Squeezy refused the call or could not be reached.</exception>
    public async Task<LemonSqueezyOrder> RefundOrderAsync(string orderId, long amountMinor, CancellationToken ct)
    {
        const string operation = LemonSqueezyOperations.RefundOrder;
        var body = LemonSqueezyRequests.RefundOrder(orderId, amountMinor);
        var text = await SendAsync(HttpMethod.Post, LemonSqueezyEndpoints.OrderRefund(orderId), operation, body, ct);
        var resource = Read<LemonSqueezyOrderAttributesWire>(text, LemonSqueezyRequests.OrdersType, operation);
        return resource.Attributes?.ToDomain(resource.Id) ?? throw Unreadable(operation);
    }

    /// <summary>Builds the exception for an answer that is not the document the call promises.</summary>
    /// <param name="operation">What was being done.</param>
    /// <returns>The exception to throw.</returns>
    private static LemonSqueezyApiException Unreadable(string operation)
    {
        return new LemonSqueezyApiException(operation, LemonSqueezyFailureKind.Unreadable);
    }

    /// <summary>Reads a body into a wire record, or answers <see langword="null"/> when it is not that JSON.</summary>
    /// <typeparam name="T">The wire record.</typeparam>
    /// <param name="text">The response body text.</param>
    /// <returns>The record, or <see langword="null"/> when the body is not JSON of that shape.</returns>
    private static T? TryRead<T>(string text)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(text, LemonSqueezyJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads a success body into its JSON:API resource, checking that it is a resource of the expected type.
    /// </summary>
    /// <typeparam name="TAttributes">The attributes of the resource.</typeparam>
    /// <param name="text">The response body text.</param>
    /// <param name="expectedType">The resource type the call promises, for example <c>checkouts</c>.</param>
    /// <param name="operation">What was being done, for the error message.</param>
    /// <returns>The resource, whose attributes may still be absent.</returns>
    /// <exception cref="LemonSqueezyApiException">The body is not a document with a resource of that type.</exception>
    private static LemonSqueezyResourceWire<TAttributes> Read<TAttributes>(
        string text, string expectedType, string operation)
        where TAttributes : class
    {
        var resource = TryRead<LemonSqueezyDocumentWire<TAttributes>>(text)?.Data;
        return resource is not null && resource.Type == expectedType ? resource : throw Unreadable(operation);
    }

    /// <summary>Sends an authorised call and returns the body of a success answer.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path below the API host.</param>
    /// <param name="operation">What is being done, for the error message.</param>
    /// <param name="jsonBody">The JSON body, or <see langword="null"/> for none.</param>
    /// <param name="ct">
    /// Cancellation token of the caller; a cancellation the caller asked for stays a cancellation.
    /// </param>
    /// <returns>The response body text.</returns>
    /// <exception cref="LemonSqueezyApiException">
    /// Lemon Squeezy answered with a failure status, answered from another host, answered with more than
    /// <see cref="MaxResponseBytes"/>, or could not be reached in time.
    /// </exception>
    private async Task<string> SendAsync(
        HttpMethod method, string path, string operation, string? jsonBody, CancellationToken ct)
    {
        var address = new Uri(LemonSqueezyEndpoints.BaseAddress + path);
        using var request = new HttpRequestMessage(method, address);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonApiMediaType));
        request.Headers.Authorization = new AuthenticationHeaderValue(BearerScheme, _apiKey);
        if (jsonBody is not null)
        {
            request.Content = new StringContent(jsonBody, Encoding.UTF8);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(JsonApiMediaType);
        }

        using var timer = new CancellationTokenSource(RequestTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timer.Token);
        try
        {
            // The headers only: with the default the client reads the whole body into memory before it returns, which
            // would make the limit on the body below no limit at all.
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token);
            RequireApiHost(response, operation);
            var text = await ReadBoundedAsync(response.Content, operation, response.StatusCode, linked.Token);
            if (response.IsSuccessStatusCode)
            {
                return text;
            }

            throw Failure(operation, response.StatusCode, text);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Only the timeout fired: the caller did not cancel. The cause is dropped: it names nothing the message
            // needs, and a network exception can carry parts of the request.
            _logger.LogWarning("Lemon Squeezy {Operation} timed out", operation);
            throw new LemonSqueezyApiException(operation, LemonSqueezyFailureKind.Timeout);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            _logger.LogWarning(
                "Lemon Squeezy {Operation} could not reach Lemon Squeezy: {Reason}", operation, ex.GetType().Name);
            throw new LemonSqueezyApiException(operation, LemonSqueezyFailureKind.Transport);
        }
    }

    /// <summary>
    /// Reads at most <see cref="MaxResponseBytes"/> of an answer body as text. The answer arrives with its headers read
    /// only (see <see cref="SendAsync"/>), so the body is still on the wire when this starts: a body that announces
    /// more than the limit is refused without a byte of it being read, and one that does not announce its length is
    /// read in steps and abandoned as soon as it passes the limit.
    /// </summary>
    /// <param name="content">The body.</param>
    /// <param name="operation">What is being done, for the error.</param>
    /// <param name="status">The HTTP status of the answer, for the error.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The body text.</returns>
    /// <exception cref="LemonSqueezyApiException">The body is longer than <see cref="MaxResponseBytes"/>.</exception>
    private static async Task<string> ReadBoundedAsync(
        HttpContent content, string operation, HttpStatusCode status, CancellationToken ct)
    {
        if (content.Headers.ContentLength > MaxResponseBytes)
        {
            throw new LemonSqueezyApiException(operation, LemonSqueezyFailureKind.TooLarge, status);
        }

        await using var stream = await content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[ReadChunkBytes];
        int read;
        while ((read = await stream.ReadAsync(chunk.AsMemory(), ct)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
            {
                throw new LemonSqueezyApiException(operation, LemonSqueezyFailureKind.TooLarge, status);
            }

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    /// <summary>
    /// Refuses an answer that did not come from the API host. The HTTP client of the host follows redirects on its own,
    /// and this plugin cannot switch that off, so a redirect to another host cannot be stopped before the request is
    /// repeated there. What this check guarantees is that such an answer is never read and never believed. An answer
    /// that does not report the address it came from is refused too: the client of the host always fills it in, so a
    /// missing one is not an answer this plugin can vouch for.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="operation">What is being done, for the error.</param>
    /// <exception cref="LemonSqueezyApiException">
    /// The final address of the answer is missing, is not https, or is not the API host.
    /// </exception>
    private void RequireApiHost(HttpResponseMessage response, string operation)
    {
        var final = response.RequestMessage?.RequestUri;
        if (final is null
            || final.Scheme != Uri.UriSchemeHttps
            || !string.Equals(final.Host, LemonSqueezyHosts.ApiHost, StringComparison.Ordinal))
        {
            _logger.LogWarning("Lemon Squeezy {Operation} was answered from a host that was not called", operation);
            throw new LemonSqueezyApiException(operation, LemonSqueezyFailureKind.RedirectedAway, response.StatusCode);
        }
    }

    /// <summary>
    /// Builds the exception for a failure answer, taking only the error title and the source pointer from the body, and
    /// only when they are on the allow list.
    /// </summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="status">The HTTP status.</param>
    /// <param name="text">The response body text; read for the title and the pointer and discarded.</param>
    /// <returns>The exception.</returns>
    private LemonSqueezyApiException Failure(string operation, HttpStatusCode status, string text)
    {
        var first = TryRead<LemonSqueezyErrorDocumentWire>(text)?.Errors?.FirstOrDefault();
        var title = LemonSqueezyErrorCodes.AcceptTitle(first?.Title);
        var pointer = LemonSqueezyErrorCodes.AcceptPointer(first?.Source?.Pointer);
        var kind = status switch
        {
            HttpStatusCode.NotFound => LemonSqueezyFailureKind.NotFound,
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => LemonSqueezyFailureKind.Unauthorized,
            HttpStatusCode.TooManyRequests => LemonSqueezyFailureKind.RateLimited,
            >= HttpStatusCode.InternalServerError => LemonSqueezyFailureKind.ServerError,
            _ when RefusalStatuses.Contains(status) => LemonSqueezyFailureKind.Refused,
            _ => LemonSqueezyFailureKind.UnexpectedStatus,
        };

        _logger.LogWarning(
            "Lemon Squeezy {Operation} answered HTTP {Status} {Title} {Pointer}",
            operation,
            (int)status,
            title,
            pointer);
        return new LemonSqueezyApiException(operation, kind, status, title, pointer);
    }
}
