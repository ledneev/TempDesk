using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using TempDesk.Models;

namespace TempDesk.Services.Clipboard;

internal static partial class HtmlClipboard
{
    internal sealed record Result(TableData? Table, IReadOnlyList<RichRun> Runs);
    private static readonly CellStyle DefaultStyle = new();

    [GeneratedRegex(@"(?i)\.([a-z0-9_-]+)\s*\{([^{}]*)\}", RegexOptions.NonBacktracking)]
    private static partial Regex ClassRule();

    [GeneratedRegex(@"(?i)^rgb\(\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})\s*\)$")]
    private static partial Regex Rgb();

    [GeneratedRegex(@"[ \t\r\n]+", RegexOptions.NonBacktracking)]
    private static partial Regex Space();

    public static Result Read(string source)
    {
        const string start = "<!--StartFragment-->", end = "<!--EndFragment-->";
        int first = source.IndexOf(start, StringComparison.OrdinalIgnoreCase);
        int last = source.LastIndexOf(end, StringComparison.OrdinalIgnoreCase);
        string fragment = first >= 0 && last >= first + start.Length
            ? source[(first + start.Length)..last] : source[source.IndexOf('<')..];
        if (!fragment.Contains("<table", StringComparison.OrdinalIgnoreCase))
        {
            if (fragment.Contains("<tr", StringComparison.OrdinalIgnoreCase))
                fragment = $"<table>{fragment}</table>";
            else if (fragment.Contains("<td", StringComparison.OrdinalIgnoreCase) ||
                     fragment.Contains("<th ", StringComparison.OrdinalIgnoreCase))
                fragment = $"<table><tr>{fragment}</tr></table>";
        }
        var doc = new HtmlDocument
        {
            OptionMaxNestedChildNodes = 128,
            OptionAutoCloseOnEnd = true,
            OptionReadEncoding = false,
            OptionFixNestedTags = true
        };
        doc.LoadHtml(fragment);
        var rules = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in ClassRule().Matches(source))
            rules[match.Groups[1].Value] = match.Groups[2].Value;

        var table = doc.DocumentNode.Descendants("table").FirstOrDefault();
        if (table is not null && ParseTable(table, rules) is { RowCount: > 0, ColumnCount: > 0 } data)
            return new Result(data, []);

        var runs = new List<RichRun>();
        ReadRuns(doc.DocumentNode, DefaultStyle, rules, runs);
        if (runs.Count > 0 && runs[^1].Text == "\n")
            runs.RemoveAt(runs.Count - 1);
        return new Result(null, runs);
    }

    private static TableData? ParseTable(HtmlNode table, Dictionary<string, string> rules)
    {
        var elements = table.Descendants("tr").Where(r => r.Ancestors("table").FirstOrDefault() == table).ToArray();
        if (elements.Length == 0)
            return null;
        var rows = new List<TableCell[]>(elements.Length);
        var merges = new List<CellMerge>();
        var spans = new Dictionary<int, int>();
        var tableStyle = Style(table, DefaultStyle, rules);
        bool hasBorders = table.GetAttributeValue("border", 0) > 0;
        long total = 0;
        for (int r = 0; r < elements.Length; r++)
        {
            var tr = elements[r];
            var row = new List<TableCell>();
            var rowStyle = Style(tr, tableStyle, rules);
            foreach (var node in tr.ChildNodes.Where(n => n.Name is "td" or "th"))
            {
                while (spans.GetValueOrDefault(row.Count) > r)
                    row.Add(new TableCell(""));
                int column = row.Count;
                int width = Math.Max(1, node.GetAttributeValue("colspan", 1));
                int height = Math.Clamp(node.GetAttributeValue("rowspan", 1), 1, elements.Length - r);
                if (width > 16384 - column)
                    throw new InvalidDataException("Слишком много столбцов в HTML-таблице для Excel.");
                var style = Style(node, rowStyle, rules);
                if (hasBorders)
                    style = style with { Border = true };
                var inline = node.Descendants().FirstOrDefault(n => n.Name is "b" or "strong" or "font" or "span" or "i" or "em");
                if (inline is not null)
                    style = Style(inline, style, rules);
                var value = new StringBuilder();
                ExtractCell(node, value);
                string text = value.ToString();
                if (text == "\u00A0")
                    text = "";
                row.Add(new TableCell(text, style == DefaultStyle ? null : style));
                if (width > 1 || height > 1)
                {
                    for (int i = column; i < column + width; i++)
                    {
                        if (spans.GetValueOrDefault(i) > r)
                            throw new InvalidDataException("Пересекающиеся объединения в HTML-таблице.");
                        spans[i] = r + height;
                        if (i != column)
                            row.Add(new TableCell(""));
                    }
                    merges.Add(new CellMerge(r, column, height, width));
                }
            }
            while (spans.GetValueOrDefault(row.Count) > r)
                row.Add(new TableCell(""));
            total += row.Count;
            if (total > 5_000_000)
                throw new InvalidDataException("Слишком большая HTML-таблица. Скопируйте её по частям.");
            rows.Add(row.ToArray());
        }
        return new TableData(rows, TableSource.Html, merges);
    }

    private static void ExtractCell(HtmlNode node, StringBuilder value)
    {
        if (node.Name is "script" or "style" or "head" or "noscript" or "template")
            return;
        if (node is HtmlTextNode text)
        {
            string decoded = WebUtility.HtmlDecode(text.Text);
            if ((decoded.Contains('\n') || decoded.Contains('\r')) && string.IsNullOrWhiteSpace(decoded))
                return;
            value.Append(decoded);
            return;
        }
        if (node.Name == "br" || (node.Name is "p" or "div" && value.Length > 0 && value[^1] != '\n'))
            value.Append('\n');
        foreach (var child in node.ChildNodes)
            ExtractCell(child, value);
    }

    private static void ReadRuns(HtmlNode node, CellStyle parent, Dictionary<string, string> rules, List<RichRun> runs)
    {
        if (node.Name is "script" or "style" or "head" or "noscript" or "template")
            return;
        if (node is HtmlTextNode text)
        {
            string value = WebUtility.HtmlDecode(Space().Replace(text.Text, " "));
            if (value == " " && (runs.Count == 0 || runs[^1].Text == "\n"))
                return;
            runs.Add(new RichRun(value, parent.Bold, parent.Italic, parent.Underline, parent.Foreground));
            return;
        }
        if (node.Name == "br")
            runs.Add(new RichRun("\n"));
        var style = Style(node, parent, rules);
        foreach (var child in node.ChildNodes)
            ReadRuns(child, style, rules, runs);
        if (node.Name is "p" or "div" or "li" or "h1" or "h2" or "h3" && runs.Count > 0 && runs[^1].Text != "\n")
            runs.Add(new RichRun("\n"));
    }

    private static CellStyle Style(HtmlNode node, CellStyle inherited, Dictionary<string, string> rules)
    {
        string classes = node.GetAttributeValue("class", "");
        string css = node.GetAttributeValue("style", "");
        foreach (string cl in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (rules.TryGetValue(cl, out string? rule))
                css = rule + ";" + css;

        string? foreground = Color(node.GetAttributeValue("color", null as string)) ?? inherited.Foreground;
        string? background = Color(node.GetAttributeValue("bgcolor", null as string)) ?? inherited.Background;
        string? alignment = node.GetAttributeValue("align", inherited.Alignment)?.ToLowerInvariant();
        bool border = inherited.Border;
        bool bold = inherited.Bold || node.Name is "th" or "strong" or "b" or "h1" or "h2" or "h3";
        bool italic = inherited.Italic || node.Name is "em" or "i";
        bool underline = inherited.Underline || node.Name == "u";
        bool forceText = inherited.ForceText || node.Attributes.Contains("x:str") ||
            WebUtility.HtmlDecode(node.GetAttributeValue("data-sheets-value", "")).Replace(" ", "").Contains("\"1\":2,");
        foreach (string pair in css.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int split = pair.IndexOf(':');
            if (split < 0)
                continue;
            string key = pair[..split].Trim().ToLowerInvariant();
            string value = pair[(split + 1)..].Replace("!important", "", StringComparison.OrdinalIgnoreCase).Trim().ToLowerInvariant();
            switch (key)
            {
                case "font-weight": bold = value is "bold" or "bolder" || int.TryParse(value, out int weight) && weight >= 600; break;
                case "font-style": italic = value == "italic"; break;
                case "text-decoration": underline = value.Contains("underline"); break;
                case "color": foreground = Color(value) ?? foreground; break;
                case "background":
                case "background-color": background = Color(value) ?? background; break;
                case "text-align": alignment = value; break;
                case "mso-number-format": forceText |= value.Contains('@') || value == "text"; break;
                default:
                    if (key.StartsWith("border", StringComparison.Ordinal) && value is not ("none" or "0" or "0px"))
                        border = true;
                    break;
            }
        }
        return new CellStyle(bold, foreground, background, alignment, border, forceText, italic, underline);
    }

    private static string? Color(string? color)
    {
        if (string.IsNullOrWhiteSpace(color))
            return null;
        color = color.Trim();
        if (color.StartsWith('#') && color.Skip(1).All(char.IsAsciiHexDigit))
        {
            if (color.Length == 7) return color;
            if (color.Length == 4) return "#" + string.Concat(color[1..].SelectMany(c => new[] { c, c }));
        }
        var match = Rgb().Match(color);
        if (match.Success && byte.TryParse(match.Groups[1].Value, out var r) &&
            byte.TryParse(match.Groups[2].Value, out var g) && byte.TryParse(match.Groups[3].Value, out var b))
            return $"#{r:X2}{g:X2}{b:X2}";
        var named = System.Drawing.Color.FromName(color);
        return named.IsKnownColor && named.A == 255 ? $"#{named.R:X2}{named.G:X2}{named.B:X2}" : null;
    }
}
