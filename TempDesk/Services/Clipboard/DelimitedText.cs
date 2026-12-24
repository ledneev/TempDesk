using System.Text;
using TempDesk.Models;

namespace TempDesk.Services.Clipboard;

public static class DelimitedText
{
    private static readonly (char Mark, TableSource Source)[] Delimiters =
        [('\t', TableSource.Tab), (';', TableSource.Semicolon), (',', TableSource.Comma)];

    public static TableData? Detect(string text)
    {
        // Count only delimiters outside quoted fields. Check all records to
        // reject an incomplete parse, including a final unterminated quote.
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
            if (mark == '\t' || mark == ';' || text.StartsWith('"'))
                return table;
            if (multiple >= 2 && multiple * 2 >= table.RowCount)
                return table;
            if (table.RowCount == 1 && (table.ColumnCount > 2 || !text.Contains(", ")) &&
                !IsDecimalPair(table.Rows[0]))
                return table;
        }
        return null;
    }

    private static bool IsDecimalPair(TableCell[] row) =>
        row.Length == 2 && row.All(c => c.Text.Length > 0 && c.Text.All(char.IsAsciiDigit));

    public static TableData Lines(string text) => Parse(text, '\0', TableSource.Lines);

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
