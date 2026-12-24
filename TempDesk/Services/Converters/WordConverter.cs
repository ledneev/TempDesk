using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using TempDesk.Models;

namespace TempDesk.Services.Converters;

public static class WordConverter
{
    public static void Write(Stream destination, ClipboardContent? content)
    {
        using var doc = WordprocessingDocument.Create(destination, WordprocessingDocumentType.Document);
        var main = doc.AddMainDocumentPart();
        var body = new Body();
        main.Document = new Document(body);
        var paragraph = body.AppendChild(new Paragraph());
        string text = content?.Text ?? "";
        var rich = content?.Rich;
        bool useRich = rich is { Count: > 0 } &&
            Comparable(text) == Comparable(string.Concat(rich.Select(r => r.Text)));
        // Trust the plain text for completeness if the HTML fragment is partial.
        foreach (var part in useRich ? rich! : [new RichRun(text)])
        {
            var lines = part.Text.ReplaceLineEndings("\n").Split('\n');
            for (int line = 0; line < lines.Length; line++)
            {
                if (line > 0)
                    paragraph = body.AppendChild(new Paragraph());
                if (lines[line].Length == 0)
                    continue;
                var run = paragraph.AppendChild(new Run());
                var props = new RunProperties();
                if (part.Bold) props.Append(new Bold());
                if (part.Italic) props.Append(new Italic());
                if (part.Color is not null) props.Append(new Color { Val = part.Color.TrimStart('#') });
                if (part.Underline) props.Append(new Underline { Val = UnderlineValues.Single });
                if (props.HasChildren)
                    run.RunProperties = props;
                string[] fields = lines[line].Split('\t');
                for (int i = 0; i < fields.Length; i++)
                {
                    if (i > 0) run.Append(new TabChar());
                    run.Append(new Text(XmlConvert.VerifyXmlChars(fields[i])) { Space = SpaceProcessingModeValues.Preserve });
                }
            }
        }
        main.Document.Save();
    }

    private static string Comparable(string text) => text.ReplaceLineEndings("\n").TrimEnd('\n');
}
