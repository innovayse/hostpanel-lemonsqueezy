using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>The checkout page language is sent only when Lemon Squeezy documents it, so a request is never refused for it.</summary>
public sealed class LemonSqueezyLocalesTests
{
    /// <summary>A documented language, with or without a region and in any case, gives its documented code.</summary>
    /// <param name="language">The language the host asked for.</param>
    /// <param name="expected">The documented locale code.</param>
    [Theory]
    [InlineData("en", "en")]
    [InlineData("RU", "ru")]
    [InlineData(" fr ", "fr")]
    [InlineData("en-US", "en")]
    [InlineData("pt_BR", "pt")]
    [InlineData("zh-CN", "zh-CN")]
    [InlineData("zh-cn", "zh-CN")]
    [InlineData("fil", "fil")]
    public void For_ADocumentedLanguage_GivesTheDocumentedCode(string language, string expected)
    {
        Assert.Equal(expected, LemonSqueezyLocales.For(language));
    }

    /// <summary>No language, one Lemon Squeezy does not document and text that is no code give nothing.</summary>
    /// <param name="language">The language the host asked for.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("hy")]
    [InlineData("zh-TW")]
    [InlineData("xx")]
    [InlineData("-en")]
    [InlineData("en\"}")]
    public void For_ALanguageThatIsNotDocumented_GivesNothing(string? language)
    {
        Assert.Null(LemonSqueezyLocales.For(language));
    }
}
