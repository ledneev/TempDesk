using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using TempDesk.Models;
using TempDesk.Services.Clipboard;
using TempDesk.Services.Converters;

namespace TempDesk.Tests;

public sealed class ExcelTests
{
    private static void Verify(TableData? table, Action<IXLWorksheet> check)
    {
        using var buffer = new MemoryStream();
        ExcelConverter.Write(buffer, table);
        buffer.Position = 0;
        using (var file = SpreadsheetDocument.Open(buffer, false))
        {
            Assert.Empty(new OpenXmlValidator().Validate(file).Select(e => $"{e.Path?.XPath}: {e.Description}"));
            Assert.Empty(file.WorkbookPart!.WorksheetParts.SelectMany(p =>
                p.Worksheet!.Descendants<DocumentFormat.OpenXml.Spreadsheet.CellFormula>()));
        }
        buffer.Position = 0;
        using var reopened = new XLWorkbook(buffer);
        check(reopened.Worksheet(1));
    }

    [Fact]
    public void EmptyWorkbookHasOneSheet() => Verify(null, sheet => Assert.Null(sheet.FirstCellUsed()));

    [Fact]
    public void TsvPreservesUnicodeEmptyCellsNewlinesQuotesAndSafeNumericTypes()
    {
        const string input = "Город\tкод\tСумма\tБаланс\tКомментарий\t\tСчёт\r\n" +
            "Йошкар-Ола 🦊\t0012\t123,50\t-3.75\t\"строка\nещё \"\"одна\"\"\"\t\t45\r\n" +
            "東京\t000000000000003\t\t2.4\tвторая\t\t0\r\n";
        var data = ClipboardAnalyzer.Analyze(input);
        Assert.Equal(OutputFormat.Xlsx, data.Recommended);
        Assert.Equal(TableSource.Tab, data.Table!.Source);
        Assert.Equal(3, data.Table.RowCount);
        Assert.Equal(7, data.Table.ColumnCount);
        Verify(data.Table, s =>
        {
            Assert.Equal("Йошкар-Ола 🦊", s.Cell("A2").GetString());
            Assert.Equal("0012", s.Cell("B2").GetText());
            Assert.Equal(123.50, s.Cell("C2").GetDouble());
            Assert.Equal("0.00", s.Cell("C2").Style.NumberFormat.Format);
            Assert.Equal(-3.75, s.Cell("D2").GetDouble());
            Assert.Equal("строка\nещё \"одна\"", s.Cell("E2").GetText().ReplaceLineEndings("\n"));
            Assert.True(s.Cell("E2").Style.Alignment.WrapText);
            Assert.True(s.Cell("F2").IsEmpty());
            Assert.Equal(45, s.Cell("G2").GetDouble());
            Assert.Equal("東京", s.Cell("A3").GetText());
            Assert.True(s.Cell("C3").IsEmpty());
            Assert.Equal(0, s.Cell("G3").GetDouble());
        });
    }

    [Fact]
    public void CsvEscapingAndEmbeddedCrLf()
    {
        const string text = "a,b,c\r\n\"посылка, дом\",\"тест \"\"раз\"\"\r\nстрока 2\",123\r\n,,\r\n";
        var table = DelimitedText.Detect(text)!;
        Assert.Equal(TableSource.Comma, table.Source);
        Assert.Equal(3, table.RowCount);
        Assert.Equal(3, table.Rows[2].Length);
        Assert.Equal("тест \"раз\"\r\nстрока 2", table.Rows[1][1].Text);
        Verify(table, s =>
        {
            Assert.Equal("посылка, дом", s.Cell("A2").GetText());
            Assert.Equal("тест \"раз\"\nстрока 2", s.Cell("B2").GetText().ReplaceLineEndings("\n"));
            Assert.Equal(123, s.Cell("C2").GetDouble());
        });
        Assert.Throws<FormatException>(() => DelimitedText.Parse("a,\"bad", ',', TableSource.Comma));
    }

    [Fact]
    public void EmbeddedTabsAndSemicolonsDoNotOverrideCorrectCsvQuoting()
    {
        var data = DelimitedText.Detect("Код,Текст\r\n123,\"один;два\tтри\"\r\n124,\"ещё;текст\"\r\n")!;
        Assert.Equal(TableSource.Comma, data.Source);
        Assert.Equal("один;два\tтри", data.Rows[1][1].Text);
        Assert.Equal(2, data.ColumnCount);
        Assert.Equal(TableSource.Comma, DelimitedText.Detect("1,\"a;b\"")!.Source);
        Assert.Equal(TableSource.Tab, DelimitedText.Detect("имя\tстоимость\nтовар\t2,45")!.Source);
    }

    [Fact]
    public void SemicolonAndDecimalCommaAreNotConfused()
    {
        var table = DelimitedText.Detect("name;amount\n\"А;Б\";24,25\nB;-2,30")!;
        Assert.Equal(TableSource.Semicolon, table.Source);
        Verify(table, s =>
        {
            Assert.Equal("А;Б", s.Cell("A2").GetText());
            Assert.Equal(24.25, s.Cell("B2").GetDouble());
            Assert.Equal(-2.30, s.Cell("B3").GetDouble(), 4);
        });
    }

    [Fact]
    public void HtmlTableTakesPriorityAndPreservesMergesStylesAndExplicitText()
    {
        const string html = """
            Version:1.0
            <html><head><style>.xl65 {font-weight:700;color:#C00000;background:rgb(200, 220, 240);text-align:center;}</style></head>
            <body><!--StartFragment--><table border=1>
            <tr><th class=xl65 colspan=2>Привет &amp; Excel</th><th>итог</th></tr>
            <tr><td rowspan=2>α<br>β</td><td style='mso-number-format:"\@"'>123</td><td>12,5</td></tr>
            <tr><td data-sheets-value='{"1":2,"2":"123"}'>123</td><td><b>=1+2</b></td></tr>
            </table><!--EndFragment--></body></html>
            """;
        var result = ClipboardAnalyzer.Analyze("wrong\tfallback", html);
        Assert.Equal(TableSource.Html, result.Table!.Source);
        Assert.Equal(3, result.Table.RowCount);
        Assert.Equal(3, result.Table.ColumnCount);
        Verify(result.Table, s =>
        {
            Assert.Equal(2, s.MergedRanges.Count);
            var header = s.Cell("A1");
            Assert.Equal("Привет & Excel", header.GetText());
            Assert.True(header.Style.Font.Bold);
            Assert.Equal(192, header.Style.Font.FontColor.Color.R);
            Assert.Equal(220, header.Style.Fill.BackgroundColor.Color.G);
            Assert.Equal(XLAlignmentHorizontalValues.Center, header.Style.Alignment.Horizontal);
            Assert.Equal(XLBorderStyleValues.Thin, s.Cell("B2").Style.Border.LeftBorder);
            Assert.Equal("α\nβ", s.Cell("A2").GetText().ReplaceLineEndings("\n"));
            Assert.Equal("123", s.Cell("B2").GetText());
            Assert.Equal("123", s.Cell("B3").GetText());
            Assert.Equal(12.5, s.Cell("C2").GetDouble());
            Assert.Equal("=1+2", s.Cell("C3").GetText());
            Assert.True(s.Cell("C3").Style.Font.Bold);
        });
    }

    [Fact]
    public void NeverCreatesFormulasAndKeepsAmbiguousValuesAsText()
    {
        string[] values = ["=SUM(A1:A5)", "+1+1", "@test", "-3+4", "1/2/25", " 12", "001", "1234567890123456",
            "'=test", "1,234", "3e9", "+44", "-0", "✓"];
        var table = DelimitedText.Detect(string.Join('\t', values))!;
        Verify(table, s =>
        {
            for (int i = 0; i < values.Length; i++)
            {
                Assert.False(s.Cell(1, i + 1).HasFormula);
                Assert.Equal(values[i], s.Cell(1, i + 1).GetText());
            }
        });
    }

    [Fact]
    public void FullTableIsWrittenBeyondPreviewAndLimitsFailClearly()
    {
        var data = DelimitedText.Detect(string.Join("\r\n", Enumerable.Range(1, 1200).Select(i => $"{i}\tданные {i}")));
        Verify(data, s => Assert.Equal("данные 1200", s.Cell("B1200").GetText()));
        Assert.Throws<InvalidDataException>(() =>
            ExcelConverter.Write(Stream.Null, DelimitedText.Lines(new string('а', 32768))));
        Assert.Equal("A", ExcelConverter.ColumnLabel(1));
        Assert.Equal("Z", ExcelConverter.ColumnLabel(26));
        Assert.Equal("AA", ExcelConverter.ColumnLabel(27));
        Assert.Equal("XFD", ExcelConverter.ColumnLabel(16384));
    }
}
