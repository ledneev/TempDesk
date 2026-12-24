using System.Text;
using TempDesk.Models;

namespace TempDesk.Services.Clipboard;

public static class DelimitedText
{
    private static readonly (char Mark, TableSource Source)[] Delimiters =
        [('\t', TableSource.Tab), (';', TableSource.Semicolon), (',', TableSource.Comma)];

    public static TableData? Detect(string text)
    {
        // A semicolon or tab inside a quoted CSV field is not evidence that
        // the whole table uses that separator. Prefer consistent row widths.
        TableData? best = null;
        double bestScore = -1;
        foreach (var (mark, source) in Delimiters)
        {
            if (!text.Contains(mark))
                continue;
            TableData table;
            try { table = Parse(text, mark, source); }
            catch (FormatException) { continue; }

            int multiple = table.Rows.Count(r => r.Length > 1);
            if (multiple == 0)
                continue;
            if (mark == ',' && !text.StartsWith('"') &&
                !(multiple >= 2 && multiple * 2 >= table.RowCount) &&
                !(table.RowCount == 1 && (table.ColumnCount > 2 || !text.Contains(", ")) &&
                  !IsDecimalPair(table.Rows[0])))
                continue;

            var sample = table.Rows.Take(200).ToArray();
            int matching = sample.Where(row => row.Length > 1).GroupBy(row => row.Length)
                .Select(g => g.Count()).DefaultIfEmpty().Max();
            double score = (double)multiple / table.RowCount + (double)matching / sample.Length;
            if (text.Contains($"{mark}\"", StringComparison.Ordinal)) score += .15;
            if (score > bestScore)
            {
                best = table;
                bestScore = score;
            }
            if (score >= 2.15) break;
        }
        return best;
    }

    private static bool IsDecimalPair(TableCell[] row) =>
        row.Length == 2 && row.All(c => c.Text.Length > 0 && c.Text.All(char.IsAsciiDigit));

    public static TableData Lines(string text) => !text.AsSpan().ContainsAny('\r', '\n')
        ? new TableData([[new TableCell(text)]], TableSource.Lines)
        : Parse(text, '\0', TableSource.Lines);

    public static TableData Parse(string text, char delimiter, TableSource source)
    {
        var rows = new List<TableCell[]>();
        var row = new List<TableCell>();
        var field = new StringBuilder();
        bool quoted = false, closed = false, atBeginning = true;
        bool quotes = delimiter != '\0';

        void AddField()
        {
            row.Add(new TableCell(field.ToString()));
            field.Clear();
            atBeginning = true;
            closed = false;
        }

        void EndRow()
        {
            AddField();
            rows.Add(row.ToArray());
            row.Clear();
        }

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c != '"')
                    field.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                {
                    quoted = false;
                    closed = true;
                }
            }
            else if (c == delimiter && quotes)
                AddField();
            else if (c is '\r' or '\n')
            {
                EndRow();
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
            }
            else if (closed)
            {
                if (c != ' ')
                    throw new FormatException("После закрывающей кавычки ожидается разделитель.");
            }
            else if (quotes && atBeginning && c == '"')
            {
                quoted = true;
                atBeginning = false;
            }
            else
            {
                atBeginning = false;
                field.Append(c);
            }
        }
        if (quoted)
            throw new FormatException("В таблице не закрыта кавычка.");
        if (row.Count > 0 || !atBeginning || rows.Count == 0)
            EndRow();
        return new TableData(rows, source);
    }
}
