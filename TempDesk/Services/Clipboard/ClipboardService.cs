using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TempDesk.Models;

namespace TempDesk.Services.Clipboard;

public static class ClipboardService
{
    private const int Attempts = 6;
    private const int MaxBytes = 128 * 1024 * 1024;
    private const uint UnicodeText = 13, Bitmap = 2;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(nint owner);

    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormatW(string name);

    [DllImport("user32.dll")]
    private static extern nint GetClipboardData(uint format);

    [DllImport("user32.dll")]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalLock(nint handle);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(nint handle);

    [DllImport("kernel32.dll")]
    private static extern nuint GlobalSize(nint handle);

    public static Task<ClipboardContent> ReadAsync()
    {
        var result = new TaskCompletionSource<ClipboardContent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { result.SetResult(ReadSnapshot()); }
            catch (Exception ex) { result.SetException(ex); }
        }) { IsBackground = true, Name = "TempDesk clipboard" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }

    private static ClipboardContent ReadSnapshot()
    {
        byte[]? html, plain, png, csv, rtf;
        BitmapSource? bitmap = null;
        for (int attempt = 1; !OpenClipboard(0); attempt++)
        {
            if (attempt == Attempts)
                throw new IOException("Буфер обмена занят. Закройте использующее его окно или нажмите «Обновить».");
            Thread.Sleep(35 * attempt);
        }
        try
        {
            // Only request known native formats. Never deserialize managed clipboard objects.
            html = Bytes(RegisterClipboardFormatW("HTML Format"));
            plain = Bytes(UnicodeText);
            csv = plain is null ? Bytes(RegisterClipboardFormatW("Csv")) : null;
            rtf = html is null ? Bytes(RegisterClipboardFormatW("Rich Text Format")) : null;
            png = Bytes(RegisterClipboardFormatW("PNG"));
            if (png is null && IsClipboardFormatAvailable(Bitmap))
            {
                nint handle = GetClipboardData(Bitmap);
                if (handle != 0)
                {
                    var image = Imaging.CreateBitmapSourceFromHBitmap(handle, 0, Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    CheckDimensions(image.PixelWidth, image.PixelHeight);
                    bitmap = new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0);
                    bitmap.Freeze();
                }
            }
        }
        finally { CloseClipboard(); }

        if (png is not null)
        {
            try
            {
                using var stream = new MemoryStream(png, false);
                var frame = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnLoad).Frames[0];
                CheckDimensions(frame.PixelWidth, frame.PixelHeight);
                frame.Freeze();
                bitmap = frame;
            }
            catch (Exception ex) when (plain is not null && ex is FileFormatException or NotSupportedException)
            {
                // Some applications provide a placeholder image alongside valid text.
            }
        }
        string? text = plain is null ? Utf8(csv) : ReadUnicode(plain);
        return ClipboardAnalyzer.Analyze(text, Utf8(html), bitmap, RtfText.Read(rtf));
    }

    private static void CheckDimensions(int width, int height)
    {
        if ((long)width * height > 64_000_000)
            throw new InvalidDataException("Слишком большое изображение. Скопируйте область до 64 мегапикселей.");
    }

    // GlobalSize returns the allocation size. Padding beyond the terminator
    // does not belong to the copied selection and may contain unrelated data.
    internal static string ReadUnicode(ReadOnlySpan<byte> bytes)
    {
        int length = 0;
        while (length + 1 < bytes.Length && (bytes[length] != 0 || bytes[length + 1] != 0))
            length += 2;
        return Encoding.Unicode.GetString(bytes[..length]);
    }

    internal static string? Utf8(byte[]? value)
    {
        if (value is null) return null;
        int end = Array.IndexOf(value, (byte)0);
        return Encoding.UTF8.GetString(value, 0, end < 0 ? value.Length : end).TrimStart('\uFEFF');
    }

    private static byte[]? Bytes(uint format)
    {
        if (format == 0 || !IsClipboardFormatAvailable(format))
            return null;
        nint handle = GetClipboardData(format);
        if (handle == 0)
            return null;
        nuint length = GlobalSize(handle);
        if (length == 0)
            return null;
        if (length > MaxBytes)
            throw new InvalidDataException("Содержимое буфера больше 128 МБ. Скопируйте меньший фрагмент.");
        nint memory = GlobalLock(handle);
        if (memory == 0)
            throw new IOException("Не удалось прочитать буфер. Нажмите «Обновить».");
        try
        {
            var bytes = new byte[(int)length];
            Marshal.Copy(memory, bytes, 0, bytes.Length);
            return bytes;
        }
        finally { GlobalUnlock(handle); }
    }

    public static async Task CopyAsync(IDataObject data)
    {
        for (int i = 1; ; i++)
        {
            try
            {
                System.Windows.Clipboard.SetDataObject(data, true);
                return;
            }
            catch (COMException) when (i < Attempts)
            {
                await Task.Delay(35 * i);
            }
        }
    }
}
