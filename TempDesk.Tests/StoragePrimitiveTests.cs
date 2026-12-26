using TempDesk.Models;
using TempDesk.Services.Settings;
using TempDesk.Services.Storage;

namespace TempDesk.Tests;

public sealed class StoragePrimitiveTests : TempFolder
{
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("..")]
    [InlineData("..\\a.txt")]
    [InlineData("C:\\Windows")]
    [InlineData("file:secret.txt")]
    [InlineData("NUL")]
    [InlineData("PRN .txt")]
    [InlineData("COM1.csv")]
    [InlineData("Lpt³.any.txt")]
    [InlineData("bad.")]
    [InlineData("file ")]
    [InlineData("a\u202eb.txt")]
    [InlineData("a?.png")]
    public void RejectsInvalidAndEscapingNames(string name) =>
        Assert.ThrowsAny<ArgumentException>(() => FileNames.Child(Folder, name));

    [Fact]
    public void NamesStayWithinWindowsLimit()
    {
        Assert.Throws<PathTooLongException>(() => FileNames.Validate(new string('f', 256)));
        Assert.Equal(255, FileNames.Candidates(new string('ф', 251) + ".txt").Skip(1).First().Length);
        Assert.Equal("Данные.JSON", FileNames.Compose("Данные.JSON", ".json"));
        Assert.Equal("Новый (2).md", FileNames.Candidates("Новый.md").Skip(1).First());
    }

    [Fact]
    public void RenameAndDeleteUseOriginalFileIdentity()
    {
        string a = Path.Combine(Folder, "исходный 😁.txt");
        string b = Path.Combine(Folder, "перенесённый.txt");
        File.WriteAllText(a, "α");
        var identity = LocalFile.Inspect(a).Identity;
        LocalFile.Move(a, b, identity);
        File.WriteAllText(a, "чужой");
        Assert.Throws<IOException>(() => LocalFile.Delete(a, identity));
        Assert.Equal("чужой", File.ReadAllText(a));
        LocalFile.Delete(b, identity);
        Assert.False(File.Exists(b));
    }

    [Fact]
    public void DeleteRefusesOccupiedFileAndNonEmptyFolder()
    {
        string folder = Directory.CreateDirectory(Path.Combine(Folder, "test")).FullName;
        string path = Path.Combine(folder, "file");
        File.WriteAllText(path, "test");
        var file = LocalFile.Inspect(path);
        var directory = LocalFile.Inspect(folder, directory: true);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Throws<IOException>(() => LocalFile.Delete(path, file.Identity));
        Assert.ThrowsAny<IOException>(() => LocalFile.Delete(folder, directory.Identity, true));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void SettingsPersistAndRecoverConservatively()
    {
        var service = new SettingsService(Path.GetDirectoryName(State));
        Assert.Equal(new AppSettings(), service.Load());
        var settings = Defaults with
        {
            Cleanup = CleanupMode.Manual, TransferDelaySeconds = 13, WarnOnExit = false,
            Theme = ThemeMode.Dark, Hotkey = "Ctrl+Alt+K", CloseToTray = true, Accent = "#0F766E"
        };
        service.Save(settings);
        Assert.Equal(settings, service.Load());
        Assert.Throws<ArgumentException>(() => service.Save(settings with { Accent = "blue" }));
        File.WriteAllText(service.SettingsPath, "{broken");
        var fallback = service.Load();
        Assert.True(service.Recovered);
        Assert.False(fallback.SweepOnStartup);
        Assert.Equal(CleanupMode.Confirm, fallback.Cleanup);
        service.Save(Defaults);
        Assert.Equal(Defaults, service.Load());
    }
}
