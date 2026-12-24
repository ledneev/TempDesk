using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TempDesk.Models;

namespace TempDesk.Services.Clipboard;

/// <summary>Reads text and basic character styles only. No OLE, fields, links or resource loading.</summary>
internal static partial class RtfText
{
    private readonly record struct Style(bool Skip, bool Bold, bool Italic, bool Underline, string? Color, int Fallback);

    [GeneratedRegex(@"\\red(\d{1,3})\\green(\d{1,3})\\blue(\d{1,3});", RegexOptions.CultureInvariant)]
    private static partial Regex RgbEntry();

    public static IReadOnlyList<RichRun>? Read(byte[]? bytes)
    {
        if (bytes is null || bytes.Length > 16 * 1024 * 1024 || !bytes.AsSpan().StartsWith(@"{\rtf"u8))
            return null;
        int terminator = Array.IndexOf(bytes, (byte)0);
        string input = Encoding.Latin1.GetString(bytes, 0, terminator < 0 ? bytes.Length : terminator);
        var colors = new List<string?> { null };
        int table = input.IndexOf(@"{\colortbl", StringComparison.Ordinal);
        if (table >= 0 && input.IndexOf('}', table) is int end && end > table)
        {
            foreach (Match match in RgbEntry().Matches(input[table..end]))
                if (byte.TryParse(match.Groups[1].Value, out var r) && byte.TryParse(match.Groups[2].Value, out var g)
                    && byte.TryParse(match.Groups[3].Value, out var b))
                    colors.Add($"#{r:X2}{g:X2}{b:X2}");
        }

        var groups = new Stack<Style>();
        var runs = new List<RichRun>();
        var buffer = new StringBuilder();
        var state = new Style(Fallback: 1, Skip: false, Bold: false, Italic: false, Underline: false, Color: null);
        int fallback = 0;
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252) ?? Encoding.Latin1;

        void Flush()
        {
            if (buffer.Length == 0) return;
            runs.Add(new RichRun(buffer.ToString(), state.Bold, state.Italic, state.Underline, state.Color));
            buffer.Clear();
        }

        void Append(char value)
        {
            if (fallback > 0) { fallback--; return; }
            if (!state.Skip) buffer.Append(value);
        }

        for (int i = 0; i < input.Length; i++)
        {
            char current = input[i];
            if (current is '\r' or '\n') continue;
            if (current == '{')
            {
                if (groups.Count >= 128) return null;
                Flush();
                groups.Push(state);
                continue;
            }
            if (current == '}')
            {
                Flush();
                if (!groups.TryPop(out state)) return null;
                continue;
            }
            if (current != '\\')
            {
                if (current < 128) Append(current);
                else Append(encoding.GetString([(byte)current])[0]);
                continue;
            }
            if (++i >= input.Length) return null;
            char token = input[i];
            if (token is '\\' or '{' or '}') { Append(token); continue; }
            if (token == '*') { state = state with { Skip = true }; continue; }
            if (token == '~') { Append('\u00A0'); continue; }
            if (token == '\'' && i + 2 < input.Length)
            {
                if (byte.TryParse(input.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
                    Append(encoding.GetString([b])[0]);
                i += 2;
                continue;
            }
            if (!char.IsAsciiLetter(token)) continue;

            int start = i;
            while (i < input.Length && char.IsAsciiLetter(input[i])) i++;
            string control = input[start..i];
            start = i;
            if (i < input.Length && input[i] == '-') i++;
            while (i < input.Length && char.IsAsciiDigit(input[i])) i++;
            int number = 1;
            if (start != i && !int.TryParse(input.AsSpan(start, i - start), CultureInfo.InvariantCulture, out number))
                return null;
            if (i == input.Length || input[i] != ' ') i--;

            if (control == "bin")
            {
                if (number < 0 || number > input.Length - i - 1) return null;
                i += number;
                continue;
            }
            if (state.Skip) continue;
            switch (control)
            {
                case "fonttbl" or "colortbl" or "stylesheet" or "info" or "pict" or "object" or "fldinst" or "filetbl"
                    or "header" or "footer" or "listtable" or "listoverridetable" or "generator" or "datafield" or "shp":
                    state = state with { Skip = true };
                    break;
                case "ansicpg" when number is 1250 or 1251 or 1252 or 1253 or 1254 or 1255 or 1256 or 1257 or 1258:
                    encoding = CodePagesEncodingProvider.Instance.GetEncoding(number) ?? encoding;
                    break;
                case "uc": state = state with { Fallback = Math.Clamp(number, 0, 16) }; break;
                case "u":
                    buffer.Append((char)number);
                    fallback = state.Fallback;
                    break;
                case "par" or "line": Append('\n'); break;
                case "tab": Append('\t'); break;
                case "b": Flush(); state = state with { Bold = number != 0 }; break;
                case "i": Flush(); state = state with { Italic = number != 0 }; break;
                case "ul" or "ulnone":
                    Flush();
                    state = state with { Underline = control != "ulnone" && number != 0 };
                    break;
                case "plain":
                    Flush();
                    state = state with { Bold = false, Italic = false, Underline = false, Color = null };
                    break;
                case "cf" when number >= 0 && number < colors.Count:
                    Flush();
                    state = state with { Color = colors[number] };
                    break;
            }
        }
        Flush();
        return groups.Count == 0 && runs.Count > 0 ? runs : null;
    }
}
