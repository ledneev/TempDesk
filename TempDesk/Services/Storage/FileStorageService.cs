using System.Text.Json;
using TempDesk.Models;
using TempDesk.Services.Cleanup;
using TempDesk.Services.Settings;

namespace TempDesk.Services.Storage;

/// <summary>One serialized writer. The UI schedules all storage operations off its dispatcher.</summary>
public sealed class FileStorageService : IDisposable
{
    private readonly string _records;
    private readonly List<FileSession> _sessions = [];
    private FileSession _current = null!;
    private bool _disposed;
    public string Folder => _current.Index.Folder;
    public string Root => _current.Index.Root;
    public int SkippedSessions { get; private set; }
    public CleanupReport StartupReport { get; private set; }

    public FileStorageService(AppSettings settings, string statePath)
    {
        _records = LocalPaths.DirectoryPath(Path.Combine(statePath, "records"), true);
        try
        {
            string[] previous = Directory.GetFiles(_records, "*.json", SearchOption.TopDirectoryOnly);
            Configure(settings);
            foreach (string journal in previous)
                Resume(journal, settings);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void Resume(string journal, AppSettings settings)
    {
        FileSession? session = null;
        try
        {
            session = FileSession.TryResume(journal);
            if (session is null)
                return;
            if (settings.SweepOnStartup && settings.Cleanup != CleanupMode.Manual)
            {
                session.SweepRequested = true;
                StartupReport += CleanupService.Run(session,
                    f => f.Pending || f.Incomplete || f.ReleasedForCleanup || session.Index.AutoOnCrash, DateTimeOffset.UtcNow);
                session.Index.AutoOnCrash = false;
                session.Save();
            }
            if (session.Index.Files.Count == 0)
            {
                session.RetireIfEmpty();
                return;
            }
            _sessions.Add(session);
            session = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or JsonException)
        {
            SkippedSessions++;
        }
        finally { session?.Dispose(); }
    }

    public void Configure(AppSettings settings)
    {
        bool automatic = settings.Cleanup == CleanupMode.Automatic;
        string root = LocalPaths.Root(settings.StorageParent);
        if (_current is null || !string.Equals(root, Root, StringComparison.OrdinalIgnoreCase))
        {
            _current = FileSession.Create(_records, settings.StorageParent, automatic);
            _sessions.Add(_current);
        }
        foreach (var session in _sessions.Where(s => s.StartedHere && s.Index.AutoOnCrash != automatic))
        {
            session.Index.AutoOnCrash = automatic;
            session.Save();
        }
        foreach (var session in _sessions.Where(s => s.Released.Count > 0))
        {
            foreach (var file in session.Index.Files.Where(f => session.Released.Contains(f.Id)).ToList())
                session.Replace(file, file with { ReleasedForCleanup = automatic });
        }
    }

    public DeskFile Create(string name, Action<Stream> writer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _current.VerifyFolder();
        using var guard = new LocalFile.DirectoryGuard(Folder);
        foreach (string candidate in FileNames.Candidates(name))
        {
            string path = FileNames.Child(Folder, candidate);
            if (Path.Exists(path))
                continue;
            FileStream stream;
            try { stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException ex) when (IsConflict(ex)) { continue; }

            OwnedFile? entry = null;
            try
            {
                using (stream)
                {
                    var identity = LocalFile.Inspect(stream.SafeFileHandle, path).Identity;
                    entry = new OwnedFile(Guid.NewGuid(), candidate, identity, Incomplete: true);
                    _current.Index.Files.Add(entry);
                    _current.Save();
                    writer(stream);
                    stream.Flush(true);
                }
                var complete = entry with { Incomplete = false };
                _current.Replace(entry, complete);
                return Describe(_current, complete);
            }
            catch
            {
                if (entry is not null)
                {
                    try
                    {
                        LocalFile.Delete(path, entry.Identity);
                        _current.Index.Files.Remove(entry);
                        _current.Save();
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // The incomplete record can be retried on the next launch.
                    }
                }
                throw;
            }
        }
        throw new IOException("Не удалось подобрать свободное имя.");
    }

    public DeskFile Import(string source)
    {
        source = LocalPaths.Normalize(source);
        using var input = LocalFile.OpenRead(source);
        return Create(Path.GetFileName(source), input.CopyTo);
    }

    public void Export(Guid id, string destination)
    {
        destination = LocalPaths.Normalize(destination);
        string directory = LocalPaths.DirectoryPath(Path.GetDirectoryName(destination)!);
        FileNames.Validate(Path.GetFileName(destination));
        if (_sessions.Any(s => LocalPaths.IsWithin(destination, s.Index.Root)) ||
            LocalPaths.IsWithin(destination, Path.GetDirectoryName(_records)!))
            throw new ArgumentException("Для сохранения выберите папку за пределами TempDesk.");
        var (session, file) = Find(id);
        using var input = LocalFile.OpenRead(session.Index.Resolve(file), file.Identity);
        using var guard = new LocalFile.DirectoryGuard(directory);
        if (Path.Exists(destination))
            throw new IOException("Такой файл уже существует. Выберите свободное имя.");
        FileIdentity? identity = null;
        try
        {
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            identity = LocalFile.Inspect(output.SafeFileHandle, destination).Identity;
            input.CopyTo(output);
            output.Flush(true);
        }
        catch
        {
            if (identity is { } own)
            {
                try { LocalFile.Delete(destination, own); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new IOException("Сохранение прервано. Не удалось убрать незавершённую копию: " + destination, ex);
                }
            }
            throw;
        }
    }

    public DeskFile Rename(Guid id, string name)
    {
        var (session, file) = Find(id);
        return Move(session, file, FileNames.Validate(name), file.Pinned);
    }

    public DeskFile SetPin(Guid id, bool pinned)
    {
        var (session, file) = Find(id);
        return Move(session, file, file.Name, pinned);
    }

    private DeskFile Move(FileSession session, OwnedFile file, string name, bool pinned)
    {
        var index = session.Index;
        if (file.Name == name && file.Pinned == pinned)
            return Describe(session, file);
        if (!pinned || !file.Pinned)
            session.VerifyFolder();
        LocalPaths.DirectoryPath(pinned ? index.Pins : index.Folder);
        string source = index.Resolve(file);
        foreach (var candidate in FileNames.Candidates(name))
        {
            bool released = !session.StartedHere && !pinned && (file.Pinned || session.Released.Contains(file.Id));
            var target = file with
            {
                Name = candidate, Pinned = pinned, Pending = !pinned && file.Pending,
                ReleasedForCleanup = released && _current.Index.AutoOnCrash
            };
            string destination = index.Resolve(target);
            if (Path.Exists(destination) && !destination.Equals(source, StringComparison.OrdinalIgnoreCase))
                continue;
            var intent = file with { MovingTo = candidate, PinTarget = pinned };
            session.Replace(file, intent);
            try { LocalFile.Move(source, destination, file.Identity); }
            catch (Exception ex)
            {
                session.Replace(intent, file);
                if (ex is IOException io && IsConflict(io))
                    continue;
                throw;
            }
            session.Replace(intent, target);
            if (released) session.Released.Add(file.Id);
            else session.Released.Remove(file.Id);
            return Describe(session, target);
        }
        throw new IOException("Не удалось переименовать файл.");
    }

    public string[] GetPaths(IEnumerable<Guid> ids, int? holdSeconds = null)
    {
        var paths = new List<string>();
        var touched = new HashSet<FileSession>();
        var deadline = DateTimeOffset.UtcNow.AddSeconds(holdSeconds ?? 0);
        foreach (Guid id in ids)
        {
            var (session, file) = Find(id);
            string path = session.Index.Resolve(file);
            LocalFile.Inspect(path, file.Identity);
            if (holdSeconds > 0 && (file.HoldUntil is null || file.HoldUntil < deadline))
            {
                session.Index.Files[session.Index.Files.IndexOf(file)] = file with { HoldUntil = deadline };
                touched.Add(session);
            }
            paths.Add(path);
        }
        foreach (var session in touched)
            session.Save();
        return paths.ToArray();
    }

    public List<DeskFile> List()
    {
        var result = new List<DeskFile>();
        foreach (var session in _sessions)
        {
            var missing = new HashSet<Guid>();
            foreach (var file in session.Index.Files)
            {
                try { result.Add(Describe(session, file)); }
                catch (FileNotFoundException) when (file.MovingTo is null && Directory.Exists(
                           file.Pinned ? session.Index.Pins : session.Index.Folder))
                {
                    missing.Add(file.Id);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    result.Add(new DeskFile(file.Id, session.Index.Resolve(file), 0,
                        session.Index.Started.LocalDateTime, file.Pinned, file.Pending, session.IsCurrent(file), ex.Message));
                }
            }
            if (missing.Count > 0)
            {
                session.Index.Files.RemoveAll(f => missing.Contains(f.Id));
                session.Save();
            }
        }
        return result.OrderByDescending(f => f.Pinned).ThenByDescending(f => f.Created).ToList();
    }

    private static DeskFile Describe(FileSession session, OwnedFile file)
    {
        string path = session.Index.Resolve(file);
        var details = LocalFile.Inspect(path, file.Identity);
        return new DeskFile(file.Id, path, details.Length, DateTime.FromFileTime(file.Identity.Created),
            file.Pinned, file.Pending, session.IsCurrent(file),
            file.Incomplete || file.MovingTo is not null ? "Операция была прервана." : null);
    }

    private (FileSession Session, OwnedFile File) Find(Guid id)
    {
        foreach (var session in _sessions)
        {
            var file = session.Index.Files.FirstOrDefault(f => f.Id == id);
            if (file is not null && !file.Incomplete && file.MovingTo is null)
                return (session, file);
        }
        throw new FileNotFoundException("Файл больше не доступен. Обновите список.");
    }

    private static bool IsConflict(IOException ex) => (ex.HResult & 0xFFFF) is 80 or 183;

    public CleanupReport Clean(IReadOnlySet<Guid>? ids = null) =>
        RunCleanup((session, file) =>
        {
            if (ids is not null && !ids.Contains(file.Id)) return false;
            session.ExplicitRetries.Add(file.Id);
            return true;
        }, DateTimeOffset.UtcNow);

    public CleanupReport Retry(DateTimeOffset now) =>
        RunCleanup((s, f) => s.CanRetry(f) && (f.Pending || f.Incomplete), now);

    public CleanupReport Finish(bool clean)
    {
        var report = clean ? RunCleanup((s, f) => s.IsCurrent(f) || f.Pending && s.CanRetry(f),
            DateTimeOffset.UtcNow) : default;
        foreach (var session in _sessions.Where(s => s.Released.Count > 0))
            foreach (var file in session.Index.Files.Where(f => session.Released.Contains(f.Id)).ToList())
                session.Replace(file, file with { ReleasedForCleanup = false });
        foreach (var session in _sessions.Where(s => s.StartedHere))
        {
            session.Index.AutoOnCrash = false;
            session.Save();
        }
        return report;
    }

    private CleanupReport RunCleanup(Func<FileSession, OwnedFile, bool> predicate, DateTimeOffset now)
    {
        CleanupReport result = default;
        foreach (var session in _sessions)
        {
            try { result += CleanupService.Run(session, f => predicate(session, f), now); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                result += new CleanupReport(0, 0, 1);
            }
        }
        return result;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        foreach (var session in _sessions)
        {
            try { session.RetireIfEmpty(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            finally { session.Dispose(); }
        }
        _sessions.Clear();
    }
}
