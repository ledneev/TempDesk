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

    public static FileIdentity Write<T>(string path, T value, bool overwrite = true)
    {
        string parent = LocalPaths.DirectoryPath(Path.GetDirectoryName(path)!, true);
        using var guard = new LocalFile.DirectoryGuard(parent);
        if (Path.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Запись в ссылку запрещена.");
        string stage = Path.Combine(parent, $"{Guid.NewGuid():N}.tmp");
        FileIdentity? id = null;
        try
        {
            using (var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                id = LocalFile.Inspect(stream.SafeFileHandle, stage).Identity;
                JsonSerializer.Serialize(stream, value, Options);
                stream.Flush(flushToDisk: true);
            }
            File.Move(stage, path, overwrite);
            return LocalFile.Inspect(path, id).Identity;
        }
        catch
        {
            if (id is { } known)
            {
                try { LocalFile.Delete(stage, known); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            throw;
        }
    }
}
