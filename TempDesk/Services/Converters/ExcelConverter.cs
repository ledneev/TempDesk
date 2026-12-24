using ClosedXML.Excel;
using TempDesk.Models;

namespace TempDesk.Services.Converters;

public static class ExcelConverter
{
    public static void Write(Stream destination, TableData? table)
    {
        if (table is { RowCount: > 1048576 } or { ColumnCount: > 16384 })
            throw new InvalidDataException("Таблица не помещается на один лист Excel (1 048 576 строк, 16 384 столбца).");
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Лист1");
        if (table is not null)
        {
            int[] widths = new int[table.ColumnCount];
            for (int r = 0; r < table.Rows.Count; r++)
            {
                var row = table.Rows[r];
                for (int c = 0; c < row.Length; c++)
                {
                    var item = row[c];
                    if (item.Text.Length > 32767)
                        throw new InvalidDataException($"В ячейке {ColumnLabel(c + 1)}{r + 1} больше 32 767 символов. Сохраните данные как CSV или TXT.");
                    if (item.Text.Length == 0 && item.Style is null)
                        continue;
                    var cell = sheet.Cell(r + 1, c + 1);
                    WriteCell(cell, item);
                    if (r < 250)
                        widths[c] = Math.Max(widths[c], Math.Min(54, item.Text.Length));
                }
            }

            foreach (var merge in table.Merges ?? [])
                sheet.Range(merge.Row + 1, merge.Column + 1, merge.Row + merge.Rows, merge.Column + merge.Columns).Merge();
            for (int c = 0; c < widths.Length; c++)
                if (widths[c] > 0)
                    sheet.Column(c + 1).Width = Math.Clamp(widths[c] * 1.15 + 3, 10, 58);
        }
        workbook.SaveAs(destination, new SaveOptions { EvaluateFormulasBeforeSaving = false });
    }

    private static void WriteCell(IXLCell cell, TableCell item)
    {
        string text = item.Text;
        if (item.Style?.ForceText != true && CellValues.TryNumber(text, out double number, out int fraction))
        {
            cell.Value = number;
            if (fraction > 0)
                cell.Style.NumberFormat.Format = "0." + new string('0', fraction);
        }
        else if (text.Length > 0)
        {
            // ClosedXML interprets one leading apostrophe as QuotePrefix.
            // Set a value, never a formula, and retain any literal apostrophe.
            cell.Value = text.StartsWith('\'') ? "'" + text : text;
            if (text.Contains('\n') || text.Contains('\r'))
                cell.Style.Alignment.WrapText = true;
        }
        if (item.Style is not { } style)
            return;
        if (style.Bold) cell.Style.Font.Bold = true;
        if (style.Italic) cell.Style.Font.Italic = true;
        if (style.Underline) cell.Style.Font.Underline = XLFontUnderlineValues.Single;
        if (style.Foreground is not null) cell.Style.Font.FontColor = XLColor.FromHtml(style.Foreground);
        if (style.Background is not null) cell.Style.Fill.BackgroundColor = XLColor.FromHtml(style.Background);
        if (style.Border) cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        if (style.Alignment is not null)
            cell.Style.Alignment.Horizontal = style.Alignment switch
            {
                "center" => XLAlignmentHorizontalValues.Center,
                "right" => XLAlignmentHorizontalValues.Right,
                "left" => XLAlignmentHorizontalValues.Left,
                _ => XLAlignmentHorizontalValues.General
            };
    }

    public static string ColumnLabel(int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(column);
        string label = "";
        while (column > 0)
        {
            column--;
            label = (char)('A' + column % 26) + label;
            column /= 26;
        }
        return label;
    }
}
