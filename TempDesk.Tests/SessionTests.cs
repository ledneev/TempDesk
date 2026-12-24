using System.Text;
using System.Text.Json.Nodes;
using TempDesk.Models;
using TempDesk.Services.Storage;

namespace TempDesk.Tests;

public sealed class SessionTests : TempFolder
{
    private FileStorageService Start(AppSettings? settings = null) => new(settings ?? Defaults, State);
    private static DeskFile Create(FileStorageService service, string name = "данные.txt") =>
        service.Create(name, s => s.Write("проверка"u8));

    [Fact]
    public void OwnsOnlyImportedCopyAndNeverCleansUntrackedItems()
    {
        string source = Path.Combine(Folder, "вход.txt");
        File.WriteAllText(source, "source");
        string folder;
        using (var storage = Start())
        {
            folder = storage.Folder;
            Assert.StartsWith(Path.Combine(Defaults.StorageParent, "TempDesk", "sessions", "session_"), folder);
            var untracked = Path.Combine(folder, "вход.txt");
            File.WriteAllText(untracked, "foreign");
            var copy = storage.Import(source);
            var second = storage.Import(source);
            Assert.Equal("вход (2).txt", copy.Name);
            Assert.Equal("вход (3).txt", second.Name);
            Assert.Equal("source", File.ReadAllText(copy.Path));
            Assert.Equal(2, storage.Finish(true).Deleted);
            Assert.False(File.Exists(copy.Path));
            Assert.False(File.Exists(second.Path));
        }
        Assert.Equal("source", File.ReadAllText(source));
        Assert.Equal("foreign", File.ReadAllText(Path.Combine(folder, "вход.txt")));
    }

    [Fact]
    public void ExplicitSaveDoesNotOverwriteOrAllowInsideTheStore()
    {
        using var storage = Start();
        var original = Create(storage);
        var path = Path.Combine(Folder, "насовсем.txt");
        storage.Export(original.Id, path);
        Assert.Throws<IOException>(() => storage.Export(original.Id, path));
        Assert.Throws<ArgumentException>(() => storage.Export(original.Id, Path.Combine(storage.Root, "copy")));
        storage.Finish(true);
        Assert.Equal("проверка", File.ReadAllText(path));
    }

    [Fact]
    public void PinnedFilesSurviveEveryCleanupAndCanBeReleased()
    {
        string path;
        Guid id;
        using (var storage = Start())
        {
            var a = Create(storage);
            id = a.Id;
            var pinned = storage.SetPin(a.Id, true);
            Assert.Equal(Path.Combine(storage.Root, "pinned"), Path.GetDirectoryName(pinned.Path));
            Assert.False(File.Exists(a.Path));
            path = storage.Rename(a.Id, "закреплён.txt").Path;
            Assert.Equal(0, storage.Clean(new HashSet<Guid> { a.Id }).Deleted);
            Assert.Equal(0, storage.Finish(true).Deleted);
        }
        using var next = Start();
        var restored = Assert.Single(next.List());
        Assert.True(restored.Pinned);
        Assert.Equal(path, restored.Path);
        var released = next.SetPin(id, false);
        Assert.False(File.Exists(path));
        Assert.Equal(1, next.Clean().Deleted);
        Assert.False(File.Exists(released.Path));
    }

    [Fact]
    public void DuplicateRenameKeepsBoth()
    {
        using var storage = Start();
        var a = Create(storage);
        var b = Create(storage, "new.txt");
        Assert.Equal("данные (2).txt", storage.Rename(b.Id, a.Name).Name);
        Assert.Equal("проверка", File.ReadAllText(a.Path));
    }

    [Fact]
    public void CleanRetriesLockedFileOnNewLaunch()
    {
        string path;
        using (var storage = Start())
        {
            var file = Create(storage);
            path = file.Path;
            using var locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
            var report = storage.Finish(true);
            Assert.Equal(1, report.Failed);
            Assert.Equal(0, report.Deleted);
            Assert.True(Assert.Single(storage.List()).Pending);
            Assert.True(File.Exists(path));
        }
        using var next = Start();
        Assert.Equal(1, next.StartupReport.Deleted);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void NoDeletionAfterSamePathReplacementOrFailedConversion()
    {
        using var storage = Start();
        Assert.Throws<InvalidOperationException>(() => storage.Create("error", s =>
        {
            s.WriteByte(1);
            throw new InvalidOperationException();
        }));
        Assert.Empty(Directory.GetFiles(storage.Folder));
        string path = Create(storage).Path;
        File.Move(path, path + ".away");
        File.WriteAllText(path, "замена");
        Assert.Equal(1, storage.Clean().Failed);
        Assert.False(Assert.Single(storage.List()).Available);
        Assert.Equal("замена", File.ReadAllText(path));
        Assert.True(File.Exists(path + ".away"));
    }

    [Fact]
    public void ActiveSessionsAreSkippedAndCrashIsRecovered()
    {
        string path;
        using (var first = Start())
        {
            path = Create(first).Path;
            using var concurrent = Start();
            Assert.NotEqual(first.Folder, concurrent.Folder);
            Assert.Empty(concurrent.List());
            concurrent.Clean();
            Assert.True(File.Exists(path));
        } // release lease without recording normal completion
        using var restarted = Start();
        Assert.Equal(1, restarted.StartupReport.Deleted);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void HoldSurvivesProcessRestartUntilDeadline()
    {
        string path;
        using (var first = Start())
        {
            var file = Create(first);
            path = Assert.Single(first.GetPaths([file.Id], 120));
            Assert.Equal(1, first.Finish(true).Deferred);
        }
        using var second = Start();
        Assert.Equal(1, second.StartupReport.Deferred);
        Assert.True(File.Exists(path));
        Assert.Equal(1, second.Retry(DateTimeOffset.UtcNow.AddMinutes(3)).Deleted);
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData(CleanupMode.Manual)]
    [InlineData(CleanupMode.Confirm)]
    [InlineData(CleanupMode.Automatic)]
    public void OptingOutOfExitCleanupIsRemembered(CleanupMode mode)
    {
        using (var first = Start(Defaults with { Cleanup = mode }))
        {
            Create(first);
            first.Finish(false);
        }
        using var next = Start();
        Assert.Single(next.List());
        Assert.Equal(0, next.Finish(true).Deleted);
        Assert.Equal(1, next.Clean().Deleted);
    }

    [Fact]
    public void CanSkipStartupSweepAndSwitchRoots()
    {
        using (var first = Start())
            Create(first);
        using var next = Start(Defaults with { SweepOnStartup = false });
        var old = Assert.Single(next.List());
        var a = Create(next);
        next.Configure(Defaults with { StorageParent = Path.Combine(Folder, "alternative") });
        var b = Create(next);
        Assert.NotEqual(Path.GetDirectoryName(a.Path), Path.GetDirectoryName(b.Path));
        Assert.Equal(2, next.Finish(true).Deleted);
        Assert.True(File.Exists(old.Path));
    }

    [Fact]
    public void EscapingJournalLeavesSessionAndOutsideFilesUntouched()
    {
        string original;
        using (var storage = Start())
            original = Create(storage).Path;
        string outside = Path.Combine(Folder, "victim.txt");
        File.WriteAllText(outside, "safe");
        string journal = Assert.Single(Directory.GetFiles(Path.Combine(State, "records"), "*.json"));
        var data = JsonNode.Parse(File.ReadAllText(journal))!;
        data["Files"]![0]!["Name"] = outside;
        File.WriteAllText(journal, data.ToJsonString());
        using var next = Start();
        Assert.Equal(1, next.SkippedSessions);
        Assert.True(File.Exists(original));
        Assert.Equal("safe", File.ReadAllText(outside));
    }

    [Fact]
    public void RefusesSymbolicDirectoryWhenWindowsAllowsCreatingLinks()
    {
        string target = Directory.CreateDirectory(Path.Combine(Folder, "target")).FullName;
        string link = Path.Combine(Folder, "link");
        try { Directory.CreateSymbolicLink(link, target); }
        catch (UnauthorizedAccessException) { return; }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) == 1314) { return; }
        try
        {
            Assert.Throws<IOException>(() => Start(Defaults with { StorageParent = link }));
            Assert.Empty(Directory.EnumerateFileSystemEntries(target));
        }
        finally { Directory.Delete(link); }
    }
}
