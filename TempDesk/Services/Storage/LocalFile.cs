using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace TempDesk.Services.Storage;

internal readonly record struct FileIdentity(ulong Volume, ulong Low, ulong High, long Created);
internal readonly record struct FileDetails(FileIdentity Identity, long Length);

/// <summary>Checks and mutates the same Windows handle, never a path looked up again.</summary>
internal static class LocalFile
{
    private const uint DeleteAccess = 0x10000, GenericRead = 0x80000000;
    private const uint OpenReparsePoint = 0x00200000, BackupSemantics = 0x02000000;
    private const int FileRenameInfo = 3, FileDispositionInfo = 4, FileIdInfo = 18;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeId { public ulong Volume, Low, High; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInfo
    {
        public FileAttributes Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out NativeInfo info);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, out NativeId info, int size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path, uint size, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, nint data, int length);

    private static Exception LastError()
    {
        int error = Marshal.GetLastWin32Error();
        var detail = new Win32Exception(error);
        return error switch
        {
            2 => new FileNotFoundException(detail.Message),
            3 => new DirectoryNotFoundException(detail.Message),
            5 => new UnauthorizedAccessException(detail.Message),
            _ => new IOException(detail.Message, unchecked((int)0x80070000) | error)
        };
    }

    private static SafeFileHandle Open(string path, uint access, FileShare share, bool directory = false)
    {
        var handle = CreateFileW(@"\\?\" + path, access, share, 0, 3,
            OpenReparsePoint | (directory ? BackupSemantics : 0), 0);
        if (handle.IsInvalid)
            throw LastError();
        return handle;
    }

    public static FileDetails Inspect(SafeFileHandle handle, string path, FileIdentity? expected = null, bool directory = false)
    {
        if (!GetFileInformationByHandle(handle, out var info) ||
            !GetFileInformationByHandleEx(handle, FileIdInfo, out var id, Marshal.SizeOf<NativeId>()))
            throw LastError();

        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
            info.Attributes.HasFlag(FileAttributes.Directory) != directory || (!directory && info.Links != 1))
            throw new IOException("Ссылки, папки и файлы с несколькими именами не обрабатываются.");

        var actualPath = new StringBuilder(path.Length + 16);
        uint count = GetFinalPathNameByHandleW(handle, actualPath, (uint)actualPath.Capacity, 0);
        if (count == 0)
            throw LastError();
        if (count >= actualPath.Capacity ||
            !string.Equals(actualPath.ToString(), @"\\?\" + path, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Фактический путь не совпал с ожидаемым.");

        long created = ((long)info.Created.dwHighDateTime << 32) | (uint)info.Created.dwLowDateTime;
        var identity = new FileIdentity(id.Volume, id.Low, id.High, created);
        if ((id.Low == 0 && id.High == 0) || (expected.HasValue && expected.Value != identity))
            throw new IOException("Файл заменён другой программой. TempDesk оставил его на диске.");
        return new FileDetails(identity, ((long)info.SizeHigh << 32) | info.SizeLow);
    }

    public static FileDetails Inspect(string path, FileIdentity? expected = null, bool directory = false)
    {
        LocalPaths.DirectoryPath(Path.GetDirectoryName(path)!);
        using var handle = Open(path, 0, FileShare.ReadWrite | FileShare.Delete, directory);
        return Inspect(handle, path, expected, directory);
    }

    public static FileStream OpenRead(string path, FileIdentity? expected = null)
    {
        LocalPaths.DirectoryPath(Path.GetDirectoryName(path)!);
        var handle = Open(path, GenericRead, FileShare.Read);
        try
        {
            Inspect(handle, path, expected);
            return new FileStream(handle, FileAccess.Read);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    public static void Delete(string path, FileIdentity expected, bool directory = false)
    {
        using var guard = new DirectoryGuard(Path.GetDirectoryName(path)!);
        using var handle = Open(path, directory ? DeleteAccess : DeleteAccess | GenericRead, FileShare.None, directory);
        Inspect(handle, path, expected, directory);
        // FileDispositionInfo also fails for a non-empty directory. No recursive fallback.
        nint value = Marshal.AllocHGlobal(4);
        try
        {
            Marshal.WriteInt32(value, 1);
            if (!SetFileInformationByHandle(handle, FileDispositionInfo, value, 4))
                throw LastError();
        }
        finally { Marshal.FreeHGlobal(value); }
    }

    public static void Move(string source, string destination, FileIdentity expected)
    {
        using var from = new DirectoryGuard(Path.GetDirectoryName(source)!);
        using var to = new DirectoryGuard(Path.GetDirectoryName(destination)!);
        using var handle = Open(source, DeleteAccess | GenericRead, FileShare.None);
        Inspect(handle, source, expected);
        byte[] name = Encoding.Unicode.GetBytes(@"\\?\" + destination);
        int lengthOffset = IntPtr.Size * 2;
        int offset = lengthOffset + 4;
        int size = offset + name.Length + 2;
        nint buffer = Marshal.AllocHGlobal(size);
        try
        {
            // FILE_RENAME_INFO, ReplaceIfExists = FALSE, RootDirectory = NULL.
            Marshal.WriteIntPtr(buffer, 0);
            Marshal.WriteIntPtr(buffer, IntPtr.Size, 0);
            Marshal.WriteInt32(buffer, lengthOffset, name.Length);
            Marshal.Copy(name, 0, buffer + offset, name.Length);
            Marshal.WriteInt16(buffer, offset + name.Length, 0);
            if (!SetFileInformationByHandle(handle, FileRenameInfo, buffer, size))
                throw LastError();
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    // Keep parent directories from being renamed while a file is being changed.
    internal sealed class DirectoryGuard : IDisposable
    {
        private readonly List<SafeFileHandle> _handles = [];

        public DirectoryGuard(string path)
        {
            string full = LocalPaths.Normalize(path);
            string current = full[..3];
            try
            {
                foreach (string part in full[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
                {
                    current = FileNames.Child(current, part);
                    var handle = Open(current, 0, FileShare.ReadWrite, directory: true);
                    _handles.Add(handle);
                    Inspect(handle, current, directory: true);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            foreach (var handle in _handles)
                handle.Dispose();
        }
    }
}
