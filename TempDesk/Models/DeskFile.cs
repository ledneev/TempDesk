namespace TempDesk.Models;

public sealed record DeskFile(Guid Id, string Path, long Size, DateTime Created, bool Pinned,
    bool Pending, bool Current, string? Problem)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public string Extension => System.IO.Path.GetExtension(Path).TrimStart('.').ToUpperInvariant();
    public string Stem => System.IO.Path.GetFileNameWithoutExtension(Path);
    public bool Available => Problem is null;
}
