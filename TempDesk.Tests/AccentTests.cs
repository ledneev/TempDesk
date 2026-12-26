using TempDesk.Services.Settings;
using TempDesk.ViewModels;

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

public sealed class AccentSettingsTests : TempFolder
{
    [Fact]
    public async Task WindowsAccentSurvivesSavingAndReopeningSettings()
    {
        var service = new SettingsService(Path.GetDirectoryName(State));
        var hex = AccentColors.Hex(AccentColors.Resolve(AccentColors.SystemAccent));
        var initial = Defaults with { Accent = hex == "#112233" ? "#445566" : "#112233" };
        var vm = new SettingsViewModel(initial, 0, settings =>
        {
            service.Save(settings);
            return Task.CompletedTask;
        });

        vm.PickAccentCommand.Execute(AccentColors.SystemAccent);
        Assert.Equal(hex, vm.AccentHex);
        Assert.Equal(AccentColors.SystemAccent, Assert.Single(vm.Accents, a => a.Selected).Id);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.False(vm.HasError, vm.Error);
        Assert.Equal(initial with { Accent = AccentColors.SystemAccent }, service.Load());

        var reopened = new SettingsViewModel(service.Load(), 0, _ => Task.CompletedTask);
        Assert.Equal(AccentColors.SystemAccent, reopened.Accent);
        Assert.Equal(hex, reopened.AccentHex);
        reopened.AccentHex = initial.Accent;
        Assert.Equal(initial.Accent, reopened.Accent);
    }

    [Fact]
    public async Task ReselectingPresetReplacesInvalidHexAndAllowsSaving()
    {
        var vm = new SettingsViewModel(Defaults, 0, _ => Task.CompletedTask) { AccentHex = "#12" };
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.True(vm.HasError);

        vm.PickAccentCommand.Execute(AccentColors.Default);
        Assert.Equal(AccentColors.Default, vm.AccentHex);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.False(vm.HasError, vm.Error);
    }
}
