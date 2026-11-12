namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Infrastructure.Configuration;

/// <summary>The setting keys of this plugin, exactly as <c>plugin.json</c> declares them.</summary>
internal static class LemonSqueezyConfigKeys
{
    /// <summary>The mode, <c>test</c> or <c>live</c>.</summary>
    public const string Mode = "mode";

    /// <summary>The alphabetic ISO 4217 currency the plugin charges in, which is the currency of the store.</summary>
    public const string Currency = "currency";

    /// <summary>The Lemon Squeezy API key of test mode, used in test mode; stored encrypted by the host.</summary>
    public const string TestApiKey = "test_api_key";

    /// <summary>The Lemon Squeezy API key of live mode, used in live mode; stored encrypted by the host.</summary>
    public const string LiveApiKey = "live_api_key";

    /// <summary>The id of the test mode store.</summary>
    public const string TestStoreId = "test_store_id";

    /// <summary>The id of the live mode store.</summary>
    public const string LiveStoreId = "live_store_id";

    /// <summary>The id of the test mode variant checkouts are created on.</summary>
    public const string TestVariantId = "test_variant_id";

    /// <summary>The id of the live mode variant checkouts are created on.</summary>
    public const string LiveVariantId = "live_variant_id";

    /// <summary>The signing secret of the webhook, for both modes; stored encrypted by the host.</summary>
    public const string WebhookSecret = "webhook_secret";
}
