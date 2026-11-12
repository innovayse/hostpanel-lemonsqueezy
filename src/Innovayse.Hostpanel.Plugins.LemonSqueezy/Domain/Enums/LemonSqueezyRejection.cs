namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

/// <summary>
/// Why the plugin itself refused to go on, though a call may have succeeded: a setting that cannot be used, an answer
/// it will not act on, or a refund it will not send. Values start at 1 and a number is never reused for another reason.
/// </summary>
internal enum LemonSqueezyRejection
{
    /// <summary>A setting the active mode needs is empty.</summary>
    SettingMissing = 1,

    /// <summary>A setting holds something that cannot be used.</summary>
    SettingInvalid = 2,

    /// <summary>The same API key is saved for both modes, so the modes could not be told apart.</summary>
    SameKeyForBothModes = 3,

    /// <summary>Lemon Squeezy created a checkout that cannot be handed to the payer.</summary>
    CheckoutNotUsable = 4,

    /// <summary>Lemon Squeezy named a payer address that is not one of its own checkout pages.</summary>
    ForeignCheckoutPage = 5,

    /// <summary>Lemon Squeezy does not know the checkout the refund is for.</summary>
    CheckoutUnknown = 6,

    /// <summary>An answer is not for the checkout or order that was asked for, or not of this store and mode.</summary>
    AnswerForAnotherResource = 7,

    /// <summary>No order is recorded for the checkout yet, so it cannot be refunded.</summary>
    OrderNotRecorded = 9,

    /// <summary>Lemon Squeezy does not know the recorded order.</summary>
    OrderUnknown = 10,

    /// <summary>The order is not paid, so it cannot be refunded.</summary>
    OrderNotPaid = 11,

    /// <summary>The order is in a currency this plugin does not charge in.</summary>
    UnsupportedCurrency = 12,

    /// <summary>The order holds an amount that cannot be read exactly.</summary>
    AmountUnreadable = 13,

    /// <summary>A refund would pass what the order was paid for.</summary>
    RefundExceedsOrder = 14,

    /// <summary>Lemon Squeezy did not confirm the refund.</summary>
    RefundNotConfirmed = 15,

    /// <summary>
    /// A refund was started earlier and its outcome is not known, so it is not sent again; an administrator checks the
    /// order in Lemon Squeezy.
    /// </summary>
    RefundOutcomeUnclear = 16,

    /// <summary>The host used one refund id for two different amounts.</summary>
    RefundChanged = 17,
}
