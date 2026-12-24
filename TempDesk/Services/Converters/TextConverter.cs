using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TempDesk.Services.Converters;

public static class TextConverter
{
    public static void Write(Stream destination, string text)
    {
        using var writer = new StreamWriter(destination, new UTF8Encoding(false, true), leaveOpen: true);
        writer.Write(text);
    }

    public static void WriteJson(Stream destination, string text, bool pretty)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            if (!pretty)
            {
                Write(destination, text);
                return;
            }
            using var writer = new Utf8JsonWriter(destination, new JsonWriterOptions
            {
                Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            document.WriteTo(writer);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Некорректный JSON. Проверьте строку {ex.LineNumber + 1}, позицию {ex.BytePositionInLine + 1} (в байтах).", ex);
        }
    }
}
