using System.Windows.Media.Imaging;

namespace TempDesk.Models;

public enum OutputFormat { Txt, Xlsx, Csv, Docx, Png, Jpg, Md, Json, Custom }
public enum ClipboardKind { Empty, Text, Table, RichText, Image, Json }
public enum TableSource { Lines, Tab, Comma, Semicolon, Html }

public sealed record CellStyle(
    bool Bold = false, string? Foreground = null, string? Background = null,
    string? Alignment = null, bool Border = false, bool ForceText = false,
    bool Italic = false, bool Underline = false);

public readonly record struct TableCell(string Text, CellStyle? Style = null);
public readonly record struct CellMerge(int Row, int Column, int Rows, int Columns);

public sealed record TableData(IReadOnlyList<TableCell[]> Rows, TableSource Source,
    IReadOnlyList<CellMerge>? Merges = null)
{
    public int RowCount => Rows.Count;
    public int ColumnCount { get; } = Rows.Count == 0 ? 0 : Rows.Max(r => r.Length);
}

public sealed record RichRun(string Text, bool Bold = false, bool Italic = false,
    bool Underline = false, string? Color = null);

public sealed record ClipboardContent(ClipboardKind Kind, string? Text = null, TableData? Table = null,
    BitmapSource? Image = null, IReadOnlyList<RichRun>? Rich = null)
{
    public static ClipboardContent Empty { get; } = new(ClipboardKind.Empty);

    public OutputFormat Recommended => Kind switch
    {
        ClipboardKind.Table => OutputFormat.Xlsx,
        ClipboardKind.Json => OutputFormat.Json,
        ClipboardKind.Image => OutputFormat.Png,
        ClipboardKind.RichText => OutputFormat.Docx,
        _ => OutputFormat.Txt
    };

    public bool Supports(OutputFormat format) => format switch
    {
        OutputFormat.Png or OutputFormat.Jpg => Image is not null,
        OutputFormat.Json => Kind == ClipboardKind.Json,
        OutputFormat.Custom => false,
        _ => Text is not null
    };
}

public sealed record ConversionOptions(OutputFormat Format, char CsvSeparator = ';',
    bool PrettyJson = true, string? CustomExtension = null)
{
    public string Extension => Format == OutputFormat.Custom ? CustomExtension ?? "" : Format.ToString().ToLowerInvariant();
}
