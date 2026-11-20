using System.Net;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Exceptions.Enums;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Exceptions;

/// <summary>
/// A call to Lemon Squeezy failed: Lemon Squeezy refused it, answered with something unreadable or from another
/// address, or did not answer. The message names the operation, the kind of failure, the HTTP status and the error
/// title and source pointer when they are on the allow list, and nothing else: no free text from the response, no
/// credential and no payer data, whatever the response held. It carries no inner exception either, because the message
/// of a network exception can name an address or part of a request, so a timeout and a transport failure end here.
/// </summary>
internal sealed class LemonSqueezyApiException : LemonSqueezyCallException
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="operation">What was being done, for example <c>create checkout</c>.</param>
    /// <param name="kind">Why the call failed.</param>
    /// <param name="httpStatus">The HTTP status, or <see langword="null"/> when there was none.</param>
    /// <param name="title">
    /// The error title Lemon Squeezy named, already checked against the allow list, or <see langword="null"/>.
    /// </param>
    /// <param name="pointer">
    /// The pointer to the request member the error is about, already checked against the allow list, or
    /// <see langword="null"/>.
    /// </param>
    public LemonSqueezyApiException(
        string operation,
        LemonSqueezyFailureKind kind,
        HttpStatusCode? httpStatus = null,
        string? title = null,
        string? pointer = null)
        : base(BuildMessage(operation, kind, httpStatus, title, pointer), ProvesNothingWasDone(kind))
    {
        Kind = kind;
        HttpStatus = httpStatus;
        Title = title;
        Pointer = pointer;
    }

    /// <summary>Gets why the call failed.</summary>
    public LemonSqueezyFailureKind Kind { get; }

    /// <summary>Gets the HTTP status, or <see langword="null"/> when there was none.</summary>
    public HttpStatusCode? HttpStatus { get; }

    /// <summary>Gets the error title from the allow list, or <see langword="null"/>.</summary>
    public string? Title { get; }

    /// <summary>Gets the source pointer from the allow list, or <see langword="null"/>.</summary>
    public string? Pointer { get; }

    /// <summary>
    /// Tells whether a kind of failure proves the request changed nothing: Lemon Squeezy answered that it refused it,
    /// that the resource is not there, or that the key may not do it.
    /// </summary>
    /// <param name="kind">Why the call failed.</param>
    /// <returns><see langword="true"/> when the request had no effect.</returns>
    private static bool ProvesNothingWasDone(LemonSqueezyFailureKind kind)
    {
        return kind is LemonSqueezyFailureKind.Refused
            or LemonSqueezyFailureKind.NotFound
            or LemonSqueezyFailureKind.Unauthorized;
    }

    /// <summary>Builds the message from the parts that are safe to show.</summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="kind">Why the call failed.</param>
    /// <param name="httpStatus">The HTTP status, or <see langword="null"/>.</param>
    /// <param name="title">The error title, or <see langword="null"/>.</param>
    /// <param name="pointer">The source pointer, or <see langword="null"/>.</param>
    /// <returns>The message.</returns>
    private static string BuildMessage(
        string operation, LemonSqueezyFailureKind kind, HttpStatusCode? httpStatus, string? title, string? pointer)
    {
        var status = httpStatus is { } code ? $", HTTP {(int)code} {code}" : string.Empty;
        var details = string.Join(", ", new[] { title, pointer }.Where(d => !string.IsNullOrEmpty(d)));
        var detail = details.Length == 0 ? string.Empty : $" ({details})";
        return $"Lemon Squeezy {operation} failed: {kind}{status}{detail}.";
    }
}
