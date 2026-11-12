using System.Net;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>A body that does not announce its length, as a chunked answer does.</summary>
internal sealed class UnsizedContent : HttpContent
{
    /// <summary>The bytes of the body.</summary>
    private readonly byte[] _bytes;

    /// <summary>Initializes the body.</summary>
    /// <param name="text">The text of the body, sent as UTF-8.</param>
    public UnsizedContent(string text)
    {
        _bytes = Encoding.UTF8.GetBytes(text);
    }

    /// <inheritdoc/>
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        return stream.WriteAsync(_bytes, 0, _bytes.Length);
    }

    /// <inheritdoc/>
    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}
