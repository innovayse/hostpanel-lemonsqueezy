using Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Http;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Infrastructure.Http;

/// <summary>Titles and pointers enter a message only when they are exactly on the allow list.</summary>
public sealed class LemonSqueezyErrorCodesTests
{
    /// <summary>A listed title is accepted unchanged.</summary>
    /// <param name="title">The title.</param>
    [Theory]
    [InlineData("Unauthorized")]
    [InlineData("Not Found")]
    [InlineData("Unprocessable Entity")]
    [InlineData("Too Many Requests")]
    public void AcceptTitle_AListedTitle_IsAccepted(string title)
    {
        Assert.Equal(title, LemonSqueezyErrorCodes.AcceptTitle(title));
    }

    /// <summary>A title that is not exactly listed is dropped: another case, spaces, free text or nothing.</summary>
    /// <param name="title">The title.</param>
    [Theory]
    [InlineData("unauthorized")]
    [InlineData("Unauthorized ")]
    [InlineData("Unauthorized\nsecret")]
    [InlineData("The API key is sk_live_123")]
    [InlineData("")]
    [InlineData(null)]
    public void AcceptTitle_AnythingElse_IsDropped(string? title)
    {
        Assert.Null(LemonSqueezyErrorCodes.AcceptTitle(title));
    }

    /// <summary>A listed pointer is accepted unchanged.</summary>
    /// <param name="pointer">The pointer.</param>
    [Theory]
    [InlineData("/data/attributes/custom_price")]
    [InlineData("/data/attributes/expires_at")]
    [InlineData("/data/attributes/product_options/redirect_url")]
    [InlineData("/data/attributes/checkout_options/discount")]
    [InlineData("/data/attributes/checkout_options/locale")]
    [InlineData("/data/attributes/checkout_data/email")]
    [InlineData("/data/relationships/variant")]
    [InlineData("/data/attributes/amount")]
    public void AcceptPointer_AListedPointer_IsAccepted(string pointer)
    {
        Assert.Equal(pointer, LemonSqueezyErrorCodes.AcceptPointer(pointer));
    }

    /// <summary>A pointer that is not exactly listed is dropped.</summary>
    /// <param name="pointer">The pointer.</param>
    [Theory]
    [InlineData("/data/attributes/secret")]
    [InlineData("/data/attributes/custom_price ")]
    [InlineData("data/attributes/custom_price")]
    [InlineData("/DATA/attributes/custom_price")]
    [InlineData("")]
    [InlineData(null)]
    public void AcceptPointer_AnythingElse_IsDropped(string? pointer)
    {
        Assert.Null(LemonSqueezyErrorCodes.AcceptPointer(pointer));
    }
}
