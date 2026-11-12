using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>A refusal names its reason and a setting key, and carries nothing else.</summary>
public sealed class LemonSqueezyRejectedExceptionTests
{
    /// <summary>The message names the reason, and the setting when there is one.</summary>
    [Fact]
    public void Message_AReasonWithASetting_NamesBoth()
    {
        var withSetting = new LemonSqueezyRejectedException(LemonSqueezyRejection.SettingMissing, "test_api_key");
        var without = new LemonSqueezyRejectedException(LemonSqueezyRejection.OrderNotRecorded);

        Assert.Equal("Lemon Squeezy refused: SettingMissing (test_api_key).", withSetting.Message);
        Assert.Equal("Lemon Squeezy refused: OrderNotRecorded.", without.Message);
        Assert.Equal("test_api_key", withSetting.Setting);
        Assert.Null(without.Setting);
    }

    /// <summary>The refusal has no inner exception, so its text is the same however it is printed.</summary>
    [Fact]
    public void ToString_ARefusal_HasNoInnerException()
    {
        var exception = new LemonSqueezyRejectedException(LemonSqueezyRejection.RefundNotConfirmed);

        Assert.Null(exception.InnerException);
        Assert.DoesNotContain("--->", exception.ToString(), StringComparison.Ordinal);
    }

    /// <summary>The numbers of the reasons never change, since they are stored by explicit value.</summary>
    [Fact]
    public void Rejection_TheMembers_KeepTheirNumbers()
    {
        Assert.Equal(1, (int)LemonSqueezyRejection.SettingMissing);
        Assert.Equal(9, (int)LemonSqueezyRejection.OrderNotRecorded);
        Assert.Equal(15, (int)LemonSqueezyRejection.RefundNotConfirmed);
    }
}
