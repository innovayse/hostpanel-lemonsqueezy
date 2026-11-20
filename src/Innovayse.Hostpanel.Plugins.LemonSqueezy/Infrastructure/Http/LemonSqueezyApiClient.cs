using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Exceptions.Enums;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Json;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Http;

/// <summary>
/// Low-level HTTP client for the Lemon Squeezy API calls this plugin uses: checkouts, orders, refunds and the reads of
/// a store and a variant. It turns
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

    /// <summary>The scheme the API key is sent under.</summary>
    private const string BearerScheme = "Bearer";

    /// <summary>The media type of every request body and answer: JSON:API.</summary>
    private const string JsonApiMediaType = "application/vnd.api+json";

    /// <summary>
    /// The longest the sending of one call, and then the reading of its answer, may each take before it counts as a
    /// timeout.
    /// </summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>The address every answer must come from: the API host over https.</summary>
    private static readonly Uri ApiOrigin = new(LemonSqueezyEndpoints.BaseAddress);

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

    /// <summary>Sends the calls with a deadline and reads their answers with a limit.</summary>
    private readonly PluginHttp _pluginHttp;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">HTTP client used for every call.</param>
    /// <param name="apiKey">The Lemon Squeezy API key of the mode.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="pluginHttp">Sends the calls with a deadline and reads their answers with a limit.</param>
    public LemonSqueezyApiClient(HttpClient http, string apiKey, ILogger logger, PluginHttp pluginHttp)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        _http = http;
        _apiKey = apiKey;
        _logger = logger;
        _pluginHttp = pluginHttp;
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

    /// <inheritdoc/>
    /// <exception cref="LemonSqueezyApiException">Lemon Squeezy refused the call or could not be reached.</exception>
    public async Task<LemonSqueezyStore?> GetStoreAsync(string storeId, CancellationToken ct)
    {
        const string operation = LemonSqueezyOperations.GetStore;
        try
        {
            var text = await SendAsync(HttpMethod.Get, LemonSqueezyEndpoints.Store(storeId), operation, null, ct);
            var resource = Read<LemonSqueezyStoreAttributesWire>(text, LemonSqueezyRequests.StoresType, operation);
            return resource.Attributes?.ToDomain(resource.Id) ?? throw Unreadable(operation);
        }
        catch (LemonSqueezyApiException ex) when (ex.Kind == LemonSqueezyFailureKind.NotFound)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="LemonSqueezyApiException">Lemon Squeezy refused the call or could not be reached.</exception>
    public async Task<LemonSqueezyVariant?> GetVariantAsync(string variantId, CancellationToken ct)
    {
        const string operation = LemonSqueezyOperations.GetVariant;
        try
        {
            var text = await SendAsync(HttpMethod.Get, LemonSqueezyEndpoints.Variant(variantId), operation, null, ct);
            var resource = Read<LemonSqueezyVariantAttributesWire>(text, LemonSqueezyRequests.VariantsType, operation);
            return resource.Attributes?.ToDomain(resource.Id) ?? throw Unreadable(operation);
        }
        catch (LemonSqueezyApiException ex) when (ex.Kind == LemonSqueezyFailureKind.NotFound)
        {
            return null;
        }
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

        HttpStatusCode? status = null;
        try
        {
            using var response = await _pluginHttp.SendAsync(_http, request, RequestTimeout, ct);
            status = response.StatusCode;
            PluginHttp.EnsureFinalHost(response, ApiOrigin);
            var body = await _pluginHttp.ReadBoundedAsync(response, MaxResponseBytes, RequestTimeout, ct);
            var text = Encoding.UTF8.GetString(body);
            if (response.IsSuccessStatusCode)
            {
                return text;
            }

            throw Failure(operation, response.StatusCode, text);
        }
        catch (PluginHttpException ex)
        {
            throw Fault(operation, ex.Fault, status);
        }
    }

    /// <summary>
    /// Turns a failure of the shared HTTP helper into this client's exception, and logs it without the cause, which
    /// can carry parts of the request.
    /// </summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="fault">What went wrong in the helper.</param>
    /// <param name="status">The HTTP status of the answer when one arrived, otherwise <see langword="null"/>.</param>
    /// <returns>The exception to throw.</returns>
    private LemonSqueezyApiException Fault(string operation, PluginHttpFault fault, HttpStatusCode? status)
    {
        switch (fault)
        {
            case PluginHttpFault.TooLarge:
                return new LemonSqueezyApiException(operation, LemonSqueezyFailureKind.TooLarge, status);
            case PluginHttpFault.UnexpectedHost:
                _logger.LogWarning("Lemon Squeezy {Operation} was answered from a host that was not called", operation);
                return new LemonSqueezyApiException(operation, LemonSqueezyFailureKind.RedirectedAway, status);
            case PluginHttpFault.Transport:
                _logger.LogWarning("Lemon Squeezy {Operation} could not reach Lemon Squeezy", operation);
                return new LemonSqueezyApiException(operation, LemonSqueezyFailureKind.Transport);
            case PluginHttpFault.TimedOut:
                _logger.LogWarning("Lemon Squeezy {Operation} timed out", operation);
                return new LemonSqueezyApiException(operation, LemonSqueezyFailureKind.Timeout);
            default:
                throw new ArgumentOutOfRangeException(nameof(fault), fault, "Unknown plugin HTTP fault.");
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
