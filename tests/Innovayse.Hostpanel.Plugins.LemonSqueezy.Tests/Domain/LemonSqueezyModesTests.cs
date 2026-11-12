using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain;
using Innovayse.Hostpanel.Plugins.LemonSqueezy.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Domain;

/// <summary>The two modes are known by exact names, and each knows its test flag and the other mode.</summary>
public sealed class LemonSqueezyModesTests
{
    /// <summary>The exact names are read as the modes and written back unchanged.</summary>
    [Fact]
    public void Read_TheExactNames_AreTheModes()
    {
        Assert.Equal(LemonSqueezyMode.Test, LemonSqueezyModes.Read("test"));
        Assert.Equal(LemonSqueezyMode.Live, LemonSqueezyModes.Read("live"));
        Assert.Equal("test", LemonSqueezyModes.NameOf(LemonSqueezyMode.Test));
        Assert.Equal("live", LemonSqueezyModes.NameOf(LemonSqueezyMode.Live));
    }

    /// <summary>
    /// A name with another case, spaces or another word is not a mode, so a typo cannot reach live money.
    /// </summary>
    /// <param name="name">The name.</param>
    [Theory]
    [InlineData("Test")]
    [InlineData("LIVE")]
    [InlineData(" live")]
    [InlineData("live ")]
    [InlineData("sandbox")]
    [InlineData("production")]
    [InlineData("")]
    [InlineData(null)]
    public void Read_AnythingButAnExactName_IsNotAMode(string? name)
    {
        Assert.Null(LemonSqueezyModes.Read(name));
    }

    /// <summary>Each mode is the other of its other, and the test flag is true for test mode only.</summary>
    [Fact]
    public void OtherAndTestFlag_EachMode_AnswersItsOwn()
    {
        Assert.Equal(LemonSqueezyMode.Live, LemonSqueezyModes.Other(LemonSqueezyMode.Test));
        Assert.Equal(LemonSqueezyMode.Test, LemonSqueezyModes.Other(LemonSqueezyMode.Live));
        Assert.True(LemonSqueezyModes.TestFlag(LemonSqueezyMode.Test));
        Assert.False(LemonSqueezyModes.TestFlag(LemonSqueezyMode.Live));
    }

    /// <summary>A value that is not a defined mode is refused instead of being given a default.</summary>
    [Fact]
    public void EveryMember_AnUndefinedMode_Throws()
    {
        var undefined = (LemonSqueezyMode)99;

        Assert.Throws<ArgumentOutOfRangeException>(() => LemonSqueezyModes.NameOf(undefined));
        Assert.Throws<ArgumentOutOfRangeException>(() => LemonSqueezyModes.Other(undefined));
        Assert.Throws<ArgumentOutOfRangeException>(() => LemonSqueezyModes.TestFlag(undefined));
    }
}
