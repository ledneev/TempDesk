using System.Text;
using TempDesk.Models;

namespace TempDesk.Services.Converters;

public static class CsvConverter
{
    public static void Write(Stream destination, TableData? table, char separator)
    {
        if (separator is not (',' or ';' or '\t'))
            throw new ArgumentException("Выберите разделитель CSV.");
        using var writer = new StreamWriter(destination, new UTF8Encoding(true, true), leaveOpen: true);
        if (table is null)
            return;
        foreach (var row in table.Rows)
        {
            for (int c = 0; c < row.Length; c++)
            {
                if (c > 0) writer.Write(separator);
                string value = CellValues.ProtectCsv(row[c].Text);
                if (value.Contains(separator) || value.AsSpan().ContainsAny('"', '\r', '\n'))
                {
                    writer.Write('"');
                    writer.Write(value.Replace("\"", "\"\""));
                    writer.Write('"');
                }
                else
                    writer.Write(value);
            }
            writer.Write("\r\n");
        }
    }
}
