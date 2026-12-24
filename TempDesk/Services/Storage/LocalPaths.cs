namespace TempDesk.Services.Storage;

internal static class LocalPaths
{
    public static string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            !char.IsAsciiLetter(path[0]) || path[1] != ':' || path.AsSpan(2).Contains(':'))
            throw new ArgumentException("Выберите абсолютный путь на локальном диске.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var drive = new DriveInfo(full[..3]);
        if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram))
            throw new IOException("Хранилище доступно только на локальном диске.");
        return full;
    }

    // Walk from the volume downwards. Never enumerate or create below a link.
    public static string DirectoryPath(string path, bool create = false)
    {
        string full = Normalize(path);
        string current = full[..3];
        foreach (string part in full[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            current = FileNames.Child(current, part);
            if (create && !Path.Exists(current))
                Directory.CreateDirectory(current);
            FileAttributes attributes = File.GetAttributes(current);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("Недоступная папка, ссылка или точка подключения. Выберите обычную папку.");
        }
        return full;
    }

    public static string Root(string parent) => Path.Combine(Normalize(parent), "TempDesk");

    public static bool IsWithin(string path, string directory)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        string full = Path.GetFullPath(path);
        return full.Equals(root, StringComparison.OrdinalIgnoreCase) ||
            full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
