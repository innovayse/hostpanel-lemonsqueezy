using System.Net;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>
/// A body that announces more than the client reads and fails the test if anyone reads it, so it proves that an answer
/// that is too large is refused from its headers, before a byte of the body is taken.
/// </summary>
internal sealed class OversizedContent : HttpContent
{
    /// <summary>The length the body announces.</summary>
    private readonly long _announced;

    /// <summary>Initializes the body.</summary>
    /// <param name="announced">The length the body announces, in bytes.</param>
    public OversizedContent(long announced)
    {
        _announced = announced;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">Always: nobody may read this body.</exception>
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        throw new InvalidOperationException("The body of an answer that is too large was read.");
    }

    /// <inheritdoc/>
    protected override bool TryComputeLength(out long length)
    {
        length = _announced;
        return true;
    }
}
