using System.Text.Json;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Dtos;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Infrastructure.Json;

/// <summary>The converter reads a whole number exactly and never writes.</summary>
public sealed class LemonSqueezyExactIntegerConverterTests
{
    /// <summary>A whole number is read; everything else reads as nothing, never rounded or wrapped.</summary>
    /// <param name="json">The JSON of the total.</param>
    /// <param name="expected">The number, or <see langword="null"/>.</param>
    [Theory]
    [InlineData("2500", 2500L)]
    [InlineData("0", 0L)]
    [InlineData("-7", -7L)]
    [InlineData("2500.0", null)]
    [InlineData("1e3", null)]
    [InlineData("\"2500\"", null)]
    [InlineData("true", null)]
    [InlineData("[2500]", null)]
    [InlineData("{}", null)]
    [InlineData("null", null)]
    [InlineData("9223372036854775808", null)]
    public void Read_AValue_IsAWholeNumberOrNothing(string json, long? expected)
    {
        var wire = JsonSerializer.Deserialize<LemonSqueezyOrderAttributesWire>(
            "{\"total\":" + json + "}", LemonSqueezyJson.Options);

        Assert.Equal(expected, wire?.Total);
    }

    /// <summary>The converter only reads: writing an amount through it is refused.</summary>
    [Fact]
    public void Write_AnAmount_IsNotSupported()
    {
        var wire = new LemonSqueezyOrderAttributesWire(Total: 1);

        Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize(wire, LemonSqueezyJson.Options));
    }
}
