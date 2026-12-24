using TempDesk.Services.Storage;

namespace TempDesk.Services.Cleanup;

public readonly record struct CleanupReport(int Deleted, int Deferred, int Failed)
{
    public static CleanupReport operator +(CleanupReport x, CleanupReport y) =>
        new(x.Deleted + y.Deleted, x.Deferred + y.Deferred, x.Failed + y.Failed);
}

internal static class CleanupService
{
    public static CleanupReport Run(FileSession session, Func<OwnedFile, bool> select, DateTimeOffset now)
    {
        var index = session.Index;
        var selected = index.Files.Where(f => !f.Pinned && f.MovingTo is null && select(f)).ToArray();
        if (selected.Length == 0)
            return default;
        session.VerifyJournal();

        // Persist intent first so a crash, sharing violation or pending upload
        // does not lose the retry or silently change the retention policy.
        if (selected.Any(file => !file.Pending))
        {
            var requests = selected.Select(file => file.Id).ToHashSet();
            for (int i = 0; i < index.Files.Count; i++)
                if (requests.Contains(index.Files[i].Id))
                    index.Files[i] = index.Files[i] with { Pending = true };
            session.Save();
        }

        int deleted = 0, deferred = 0, failed = 0;
        var removed = new HashSet<Guid>();
        foreach (var file in selected)
        {
            if (file.HoldUntil > now)
            {
                deferred++;
                continue;
            }
            try
            {
                session.VerifyFolder();
                LocalFile.Delete(index.Resolve(file), file.Identity);
                deleted++;
            }
            catch (FileNotFoundException)
            {
                // Already removed manually. Do not count as a successful deletion.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed++;
                continue;
            }
            removed.Add(file.Id);
        }
        if (removed.Count > 0)
        {
            index.Files.RemoveAll(f => removed.Contains(f.Id));
            session.Save();
        }
        return new CleanupReport(deleted, deferred, failed);
    }
}
