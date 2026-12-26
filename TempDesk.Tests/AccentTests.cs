using TempDesk.Services.Settings;

namespace TempDesk.Tests;

public sealed class AccentTests
{
    [Theory]
    [InlineData("#235ddc", "#235DDC")]
    [InlineData("0f766e", "#0F766E")]
    [InlineData(" SYSTEM ", "system")]
    public void CanonicalAccentKeepsStableIds(string input, string expected) =>
        Assert.Equal(expected, AccentColors.Canonical(input));

    [Theory]
    [InlineData("")]
    [InlineData("blue")]
    [InlineData("#12")]
    [InlineData("#GGHHII")]
    [InlineData("#235DDC00")]
    public void RejectsUnknownAccent(string input) =>
        Assert.False(AccentColors.IsKnown(input));
}
