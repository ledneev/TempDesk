using System.Text;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;
using TempDesk.Models;
using TempDesk.Services.Clipboard;
using TempDesk.Services.Converters;
using TempDesk.Services.Storage;
using TableCell = TempDesk.Models.TableCell;
using Color = DocumentFormat.OpenXml.Wordprocessing.Color;

namespace TempDesk.Tests;

public sealed class ConversionTests : TempFolder
{
    private static byte[] ConvertFile(ConversionOptions options, ClipboardContent? content)
    {
        using var buffer = new MemoryStream();
        FileConversionService.Write(buffer, options, content);
        return buffer.ToArray();
    }

    [Theory]
    [InlineData("Тест, проверка!", OutputFormat.Txt)]
    [InlineData("А\tБ", OutputFormat.Xlsx)]
    [InlineData("mail,cost\nsample,4", OutputFormat.Xlsx)]
    [InlineData("{\"name\":\"Иван\",\"цены\":[3,4]}", OutputFormat.Json)]
    [InlineData(" \r\n[]\r\n", OutputFormat.Json)]
    public void RecommendsFormats(string value, OutputFormat expected)
    {
        var data = ClipboardAnalyzer.Analyze(value);
        Assert.Equal(expected, data.Recommended);
        Assert.True(data.Supports(expected));
        Assert.False(data.Supports(OutputFormat.Png));
        Assert.False(data.Supports(OutputFormat.Custom));
    }

    [Theory]
    [InlineData(OutputFormat.Txt)]
    [InlineData(OutputFormat.Md)]
    public void PlainTextStaysByteExact(OutputFormat type)
    {
        const string text = "# Отчёт 👩🏽‍💻\r\n* тест\n\n\t1  \r";
        Assert.Equal(Encoding.UTF8.GetBytes(text), ConvertFile(new(type), ClipboardAnalyzer.Analyze(text)));
    }

    [Theory]
    [InlineData(';')]
    [InlineData(',')]
    [InlineData('\t')]
    public void CsvIsBomEncodedEscapedAndFormulaSafe(char separator)
    {
        string[] fields = ["hello,world", "a;b", "a\tb", "one\r\ntwo", "а\"б", "=SUM(A1)", "  @x", "+1", "-12,50", "-1+2", "0005", ""];
        var table = new TableData([fields.Select(f => new TableCell(f)).ToArray()], TableSource.Html);
        byte[] file = ConvertFile(new(OutputFormat.Csv, separator), new ClipboardContent(ClipboardKind.Table, "fallback", table));
        Assert.True(file.AsSpan().StartsWith(Encoding.UTF8.Preamble));
        var parsed = DelimitedText.Parse(Encoding.UTF8.GetString(file[3..]), separator, TableSource.Comma);
        string[] expected = ["hello,world", "a;b", "a\tb", "one\r\ntwo", "а\"б", "'=SUM(A1)", "'  @x", "'+1", "-12,50", "'-1+2", "0005", ""];
        Assert.Equal(expected, Assert.Single(parsed.Rows).Select(cell => cell.Text));
    }

    [Fact]
    public void JsonIsValidatedBeforeSavingAndCanBeKeptAsIs()
    {
        var invalid = ClipboardAnalyzer.Analyze("{oops}");
        Assert.False(invalid.Supports(OutputFormat.Json));
        Assert.Contains("JSON", Assert.Throws<InvalidDataException>(() => ConvertFile(new(OutputFormat.Json), invalid)).Message);
        const string input = "{\"город\":\"Тула\",\"n\":1.23}";
        var content = ClipboardAnalyzer.Analyze(input);
        Assert.Equal(input, Encoding.UTF8.GetString(ConvertFile(new(OutputFormat.Json, PrettyJson: false), content)));
        byte[] pretty = ConvertFile(new(OutputFormat.Json), content);
        Assert.Contains("\n", Encoding.UTF8.GetString(pretty));
        using var json = JsonDocument.Parse(pretty);
        Assert.Equal("Тула", json.RootElement.GetProperty("город").GetString());
        Assert.Equal("{}", Encoding.UTF8.GetString(ConvertFile(new(OutputFormat.Json), null)));
    }

    [Fact]
    public void DocxHasParagraphsAndSafeFormattingWithoutActiveResources()
    {
        const string html = """
            <html><body><p><strong>Текст</strong> <em style='color:#123456'>кириллица</em></p><p><u>два</u></p>
            <script>ignore()</script><img src="https://invalid.example/ignored"/></body></html>
            """;
        var data = ClipboardAnalyzer.Analyze("Текст кириллица\r\nдва", html);
        Assert.Equal(OutputFormat.Docx, data.Recommended);
        using var stream = new MemoryStream(ConvertFile(new(OutputFormat.Docx), data));
        using var file = WordprocessingDocument.Open(stream, false);
        Assert.Empty(new OpenXmlValidator().Validate(file));
        Assert.Empty(file.MainDocumentPart!.ExternalRelationships);
        var body = file.MainDocumentPart.Document!.Body!;
        Assert.Equal(["Текст кириллица", "два"], body.Elements<Paragraph>().Select(p => p.InnerText));
        Assert.Single(body.Descendants<Bold>());
        Assert.Single(body.Descendants<Italic>());
        Assert.Single(body.Descendants<Underline>());
        Assert.Equal("123456", Assert.Single(body.Descendants<Color>()).Val!.Value);
    }

    [Fact]
    public void RtfExtractsStyledUnicodeAndSkipsObjectFields()
    {
        const string input = @"{\rtf1\ansi\ansicpg1251{\fonttbl{\f0 Arial;}}{\colortbl;\red1\green2\blue3;}{\b \'cf\'f0\'e8\'e2\'e5\'f2}\par {\i\cf1 \u937?}{\object ignored}{\*\fldinst ignored}}";
        var rich = RtfText.Read(Encoding.ASCII.GetBytes(input));
        var content = ClipboardAnalyzer.Analyze(null, rich: rich);
        Assert.Equal("Привет\nΩ", content.Text);
        Assert.Equal(OutputFormat.Docx, content.Recommended);
        Assert.True(rich![0].Bold);
        Assert.True(rich[^1].Italic);
        Assert.Equal("#010203", rich[^1].Color);
        Assert.Null(RtfText.Read("invalid"u8.ToArray()));
    }

    [Fact]
    public void ValidEmptyFilesAndCustomExtensions()
    {
        using var storage = new FileStorageService(Defaults, State);
        foreach (var type in new[] { OutputFormat.Txt, OutputFormat.Md, OutputFormat.Custom })
        {
            var file = FileConversionService.Create(storage, "empty", new(type, CustomExtension: "log"), null);
            Assert.Empty(File.ReadAllBytes(file.Path));
        }
        foreach (var type in new[] { OutputFormat.Docx, OutputFormat.Custom })
        {
            using var doc = WordprocessingDocument.Open(new MemoryStream(ConvertFile(new(type, CustomExtension: "docx"), null)), false);
            Assert.Empty(new OpenXmlValidator().Validate(doc));
            Assert.Single(doc.MainDocumentPart!.Document!.Body!.Elements<Paragraph>());
        }
        using var workbook = SpreadsheetDocument.Open(new MemoryStream(
            ConvertFile(new(OutputFormat.Custom, CustomExtension: "xlsx"), null)), false);
        Assert.Empty(new OpenXmlValidator().Validate(workbook));
        Assert.Throws<InvalidOperationException>(() => ConvertFile(new(OutputFormat.Custom, CustomExtension: "png"), null));
        Assert.Throws<InvalidOperationException>(() => ConvertFile(new(OutputFormat.Png), ClipboardAnalyzer.Analyze("one")));
    }

    [Theory]
    [InlineData(OutputFormat.Png)]
    [InlineData(OutputFormat.Jpg)]
    public void ImagesRoundtripWithTransparencyOrWhiteMatte(OutputFormat output)
    {
        const int edge = 12;
        var source = BitmapSource.Create(edge, edge, 96, 96, PixelFormats.Bgra32, null, new byte[edge * edge * 4], edge * 4);
        source.Freeze();
        var content = ClipboardAnalyzer.Analyze(null, image: source);
        Assert.Equal(OutputFormat.Png, content.Recommended);
        Assert.False(content.Supports(OutputFormat.Xlsx));
        using var stream = new MemoryStream(ConvertFile(new(output), content));
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Assert.Equal(output == OutputFormat.Png, decoder is PngBitmapDecoder);
        Assert.Equal(output == OutputFormat.Jpg, decoder is JpegBitmapDecoder);
        var frame = Assert.Single(decoder.Frames);
        Assert.Equal(edge, frame.PixelWidth);
        var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[edge * edge * 4];
        bgra.CopyPixels(pixels, edge * 4, 0);
        if (output == OutputFormat.Png)
            Assert.Equal(0, pixels[3]);
        else
            Assert.All(pixels, b => Assert.InRange(b, (byte)250, (byte)255));
    }
}
