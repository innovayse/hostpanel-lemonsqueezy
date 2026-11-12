namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

/// <summary>How an attempt to record the order of a checkout in the plugin's store ended. Values start at 1.</summary>
internal enum LemonSqueezyRecordOutcome
{
    /// <summary>A new entry was written.</summary>
    Recorded = 1,

    /// <summary>The entry already names this order, so nothing was written.</summary>
    AlreadyRecorded = 2,

    /// <summary>An entry names another order and was left alone.</summary>
    KeptOther = 3,

    /// <summary>The entry was replaced by this order.</summary>
    Replaced = 4,
}
