using System.Text.Json;
using System.Text.Json.Serialization;
using TempDesk.Services.Storage;

namespace TempDesk.Services.Settings;

internal static class JsonStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public static T Read<T>(string path)
    {
        LocalPaths.DirectoryPath(Path.GetDirectoryName(path)!);
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Служебный файл не должен быть ссылкой.");
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<T>(stream, Options) ?? throw new JsonException();
    }

    public static void Write<T>(string path, T value)
    {
        string parent = LocalPaths.DirectoryPath(Path.GetDirectoryName(path)!, true);
        using var guard = new LocalFile.DirectoryGuard(parent);
        if (Path.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Запись в ссылку запрещена.");
        string stage = Path.Combine(parent, $"{Guid.NewGuid():N}.tmp");
        using (var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, value, Options);
            stream.Flush(flushToDisk: true);
        }
        File.Move(stage, path, overwrite: true);
    }
}
