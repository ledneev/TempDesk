using System.Text.Json;
using System.Windows.Media.Imaging;
using TempDesk.Models;

namespace TempDesk.Services.Clipboard;

public static class ClipboardAnalyzer
{
    public static ClipboardContent Analyze(string? text, string? html = null, BitmapSource? image = null,
        IReadOnlyList<RichRun>? rich = null)
    {
        if (html?.Contains('<') == true)
        {
            HtmlClipboard.Result? parsed = null;
            try { parsed = HtmlClipboard.Read(html); }
            catch (Exception ex) when (text is not null && ex is ArgumentException or FormatException or InvalidProgramException)
            {
                // Incomplete markup is common. Keep the independent plain text representation.
            }
            if (parsed?.Table is { } data)
            {
                text ??= string.Join("\r\n", data.Rows.Select(row => string.Join('\t', row.Select(cell => cell.Text))));
                return new ClipboardContent(ClipboardKind.Table, text, data, image);
            }
            if (parsed?.Runs.Count > 0)
                rich = parsed.Runs;
        }
        if (rich is { Count: > 0 })
            text ??= string.Concat(rich.Select(r => r.Text));
        if (string.IsNullOrEmpty(text))
            return image is not null ? new ClipboardContent(ClipboardKind.Image, Image: image) : ClipboardContent.Empty;

        if (IsJson(text))
            return new ClipboardContent(ClipboardKind.Json, text, Image: image, Rich: rich);
        if (DelimitedText.Detect(text) is { } table)
            return new ClipboardContent(ClipboardKind.Table, text, table, image, rich);
        bool formatted = rich?.Any(r => r.Bold || r.Italic || r.Underline || r.Color is not null) == true;
        return new ClipboardContent(formatted ? ClipboardKind.RichText : ClipboardKind.Text, text, Image: image, Rich: rich);
    }

    private static bool IsJson(string text)
    {
        try
        {
            using var json = JsonDocument.Parse(text);
            return true;
        }
        catch (JsonException) { return false; }
    }
}
