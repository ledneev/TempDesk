using System.Diagnostics;
using TempDesk.Services.Storage;

namespace TempDesk.Services;

internal static class ShellService
{
    private static readonly HashSet<string> Documents = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".xlsx", ".csv", ".docx", ".png", ".jpg", ".jpeg", ".md", ".json",
        ".pdf", ".gif", ".webp", ".bmp", ".odt", ".ods", ".rtf"
    };

    public static bool NeedsConfirmation(string path) => !Documents.Contains(Path.GetExtension(path));

    public static void Open(string path) =>
        Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true, Verb = "open" });

    public static void Folder(string path) => Open(LocalPaths.DirectoryPath(path));

    public static void Reveal(string path)
    {
        LocalPaths.DirectoryPath(Path.GetDirectoryName(path)!);
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        Process.Start(new ProcessStartInfo(explorer, $"/select,\"{path}\"") { UseShellExecute = false });
    }
}
