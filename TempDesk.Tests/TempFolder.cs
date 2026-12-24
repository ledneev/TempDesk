using TempDesk.Models;

namespace TempDesk.Tests;

public abstract class TempFolder : IDisposable
{
    protected string Folder { get; } = Directory.CreateTempSubdirectory("TempDesk-tests-").FullName;
    protected string State => Path.Combine(Folder, "local", "TempDesk");
    protected AppSettings Defaults => new() { StorageParent = Path.Combine(Folder, "user") };

    public void Dispose()
    {
        if (Directory.Exists(Folder))
            Directory.Delete(Folder, recursive: true);
        GC.SuppressFinalize(this);
    }
}
