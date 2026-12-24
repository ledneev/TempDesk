using System.Globalization;
using System.Text.Json.Serialization;
using TempDesk.Services.Settings;

namespace TempDesk.Services.Storage;

internal sealed record OwnedFile(Guid Id, string Name, FileIdentity Identity, bool Pinned = false,
    bool Pending = false, DateTimeOffset? HoldUntil = null, bool Incomplete = false,
    string? MovingTo = null, bool PinTarget = false, bool ReleasedForCleanup = false);

internal sealed class SessionIndex
{
    public required Guid Id { get; init; }
    public required DateTimeOffset Started { get; init; }
    public required string Parent { get; init; }
    public required FileIdentity FolderId { get; init; }
    public required bool AutoOnCrash { get; set; }
    public required List<OwnedFile> Files { get; init; }

    [JsonIgnore] public string Root => LocalPaths.Root(Parent);
    [JsonIgnore] public string Folder => SessionFolder(Parent, Started, Id);
    [JsonIgnore] public string Pins => Path.Combine(Root, "pinned");

    public static string SessionFolder(string parent, DateTimeOffset started, Guid id) =>
        Path.Combine(LocalPaths.Root(parent), "sessions",
            string.Create(CultureInfo.InvariantCulture, $"session_{started:yyyyMMdd}_{id:N}"));

    public string Resolve(OwnedFile file) => FileNames.Child(file.Pinned ? Pins : Folder, file.Name);

    public void Validate(Guid id)
    {
        if (Id == Guid.Empty || Id != id || Files is null || Started == default || FolderId == default ||
            LocalPaths.Normalize(Parent) != Parent)
            throw new InvalidDataException("Повреждён журнал сессии.");
        var ids = new HashSet<Guid>();
        foreach (var file in Files)
        {
            if (file is null || file.Id == Guid.Empty || !ids.Add(file.Id) || file.Identity == default)
                throw new InvalidDataException("Некорректная запись файла.");
            FileNames.Validate(file.Name);
            if (file.MovingTo is not null)
                FileNames.Validate(file.MovingTo);
        }
    }
}

internal sealed class FileSession : IDisposable
{
    private readonly FileStream _lease;
    private readonly string _journal;
    private FileIdentity? _journalIdentity;
    public SessionIndex Index { get; }
    public bool StartedHere { get; }
    public bool SweepRequested { get; set; }
    public HashSet<Guid> Released { get; } = [];
    public HashSet<Guid> ExplicitRetries { get; } = [];
    public bool IsCurrent(OwnedFile file) => StartedHere || Released.Contains(file.Id);
    public bool CanRetry(OwnedFile file) => IsCurrent(file) || SweepRequested || ExplicitRetries.Contains(file.Id);

    public void VerifyJournal()
    {
        if (_journalIdentity is { } known)
            LocalFile.Inspect(_journal, known);
    }

    private FileSession(FileStream lease, string journal, SessionIndex index, bool startedHere)
    {
        _lease = lease;
        _journal = journal;
        Index = index;
        StartedHere = startedHere;
        if (!startedHere)
            _journalIdentity = LocalFile.Inspect(journal).Identity;
    }

    private static FileStream Claim(string records, Guid id) =>
        new(Path.Combine(records, $"{id:N}.lock"), FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.None, 1, FileOptions.DeleteOnClose);

    public static FileSession Create(string records, string parent, bool autoOnCrash)
    {
        var id = Guid.NewGuid();
        var lease = Claim(records, id);
        try
        {
            var started = DateTimeOffset.UtcNow;
            parent = LocalPaths.Normalize(parent);
            string folder = SessionIndex.SessionFolder(parent, started, id);
            if (Path.Exists(folder))
                throw new IOException("Конфликт имён сессий.");
            LocalPaths.DirectoryPath(folder, true);
            LocalPaths.DirectoryPath(Path.Combine(LocalPaths.Root(parent), "pinned"), true);
            var index = new SessionIndex
            {
                Id = id, Parent = parent, Started = started, AutoOnCrash = autoOnCrash,
                FolderId = LocalFile.Inspect(folder, directory: true).Identity, Files = []
            };
            var session = new FileSession(lease, Path.Combine(records, $"{id:N}.json"), index, true);
            session.Save();
            return session;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    public static FileSession? TryResume(string journal)
    {
        if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(journal), "N", out var id))
            return null;
        FileStream lease;
        try { lease = Claim(Path.GetDirectoryName(journal)!, id); }
        catch (IOException) { return null; } // Another instance owns this session.
        try
        {
            var index = JsonStore.Read<SessionIndex>(journal);
            index.Validate(id);
            var session = new FileSession(lease, journal, index, false);
            session.RecoverMoves();
            return session;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    // A rename/pin intent is durable before changing the filesystem. Recovery
    // accepts a destination only if it still has the exact recorded identity.
    private void RecoverMoves()
    {
        foreach (var file in Index.Files.Where(f => f.MovingTo is not null).ToArray())
        {
            var target = file with { Name = file.MovingTo!, Pinned = file.PinTarget, Pending = !file.PinTarget && file.Pending,
                MovingTo = null, PinTarget = false };
            try
            {
                LocalFile.Inspect(Index.Resolve(target), target.Identity);
                Replace(file, target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LocalFile.Inspect(Index.Resolve(file), file.Identity);
                Replace(file, file with { MovingTo = null, PinTarget = false });
            }
        }
    }

    public void Save()
    {
        VerifyJournal();
        _journalIdentity = JsonStore.Write(_journal, Index, overwrite: _journalIdentity is not null);
    }

    public void Replace(OwnedFile original, OwnedFile replacement)
    {
        int position = Index.Files.IndexOf(original);
        Index.Files[position] = replacement;
        try { Save(); }
        catch
        {
            Index.Files[position] = original;
            throw;
        }
    }

    public void VerifyFolder() => LocalFile.Inspect(Index.Folder, Index.FolderId, directory: true);

    public void RetireIfEmpty()
    {
        if (Index.Files.Count != 0)
            return;
        try { LocalFile.Delete(Index.Folder, Index.FolderId, directory: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An untracked file or a replaced directory must remain untouched.
        }
        if (_journalIdentity is { } known)
            LocalFile.Delete(_journal, known);
    }

    public void Dispose() => _lease.Dispose();
}
