using TempDesk.Models;
using TempDesk.Services.Clipboard;
using TempDesk.Services.Storage;

namespace TempDesk.Services.Converters;

public static class FileConversionService
{
    public static DeskFile Create(FileStorageService storage, string name, ConversionOptions options, ClipboardContent? content)
    {
        string filename = FileNames.Compose(name, options.Extension);
        return storage.Create(filename, output => Write(output, options, content));
    }

    public static void Write(Stream output, ConversionOptions options, ClipboardContent? content)
    {
        var format = options.Format;
        if (format == OutputFormat.Custom)
        {
            if (content is not null)
                throw new InvalidOperationException("Содержимое буфера требует известного формата.");
            string extension = options.Extension.Trim().TrimStart('.');
            if (extension.Equals("jpeg", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Для JPEG скопируйте изображение.");
            if (!Enum.TryParse(extension, true, out OutputFormat known) || !Enum.GetNames<OutputFormat>()
                    .Contains(extension, StringComparer.OrdinalIgnoreCase))
                return; // Arbitrary empty file, explicitly requested by the user.
            format = known;
        }

        if (format == OutputFormat.Json && content is not null && content.Text is not null)
        {
            TextConverter.WriteJson(output, content.Text, options.PrettyJson);
            return;
        }
        if (content is not null && !content.Supports(format))
            throw new InvalidOperationException("Содержимое буфера не подходит для выбранного формата.");

        TableData? Table() => content?.Table ?? (content?.Text is { } text ? DelimitedText.Lines(text) : null);

        switch (format)
        {
            case OutputFormat.Txt:
            case OutputFormat.Md:
                TextConverter.Write(output, content?.Text ?? "");
                break;
            case OutputFormat.Json:
                TextConverter.WriteJson(output, "{}", options.PrettyJson);
                break;
            case OutputFormat.Xlsx:
                ExcelConverter.Write(output, Table());
                break;
            case OutputFormat.Csv:
                CsvConverter.Write(output, Table(), options.CsvSeparator);
                break;
            case OutputFormat.Docx:
                WordConverter.Write(output, content);
                break;
            case OutputFormat.Png:
            case OutputFormat.Jpg:
                if (content?.Image is null)
                    throw new InvalidOperationException("Для этого формата скопируйте изображение.");
                ImageConverter.Write(output, content.Image, format == OutputFormat.Jpg);
                break;
            case OutputFormat.Custom:
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(options));
        }
    }
}
