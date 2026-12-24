using System.Text.RegularExpressions;

namespace TempDesk.Services.Storage;

internal static partial class FileNames
{
    [GeneratedRegex(@"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeviceName();

    public static string Validate(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.EndsWith(' ') || name.EndsWith('.'))
            throw new ArgumentException("Введите имя без точки или пробела в конце.");
        if (name.Length > 255)
            throw new PathTooLongException("Имя файла с расширением должно занимать не более 255 символов.");
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.Any(c => c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069'))
            throw new ArgumentException("В имени файла есть недопустимые символы или путь.");
        if (DeviceName().IsMatch(name.Split('.')[0].TrimEnd()))
            throw new ArgumentException("Это имя зарезервировано Windows. Выберите другое.");
        return name;
    }

    public static string Compose(string stem, string extension)
    {
        Validate(stem);
        extension = extension.Trim().TrimStart('.');
        if (extension.Length == 0 || extension.Contains('.') || extension.Any(char.IsWhiteSpace))
            throw new ArgumentException("Укажите расширение без пробелов и дополнительных точек.");
        return Validate(stem.EndsWith("." + extension, StringComparison.OrdinalIgnoreCase)
            ? stem : $"{stem}.{extension}");
    }

    public static string Child(string directory, string name)
    {
        var parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var full = Path.GetFullPath(Path.Combine(parent, Validate(name)));
        if (!string.Equals(parent, Path.GetDirectoryName(full), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Путь выходит за пределы папки TempDesk.");
        if (full.Length >= 32760)
            throw new PathTooLongException();
        return full;
    }

    public static IEnumerable<string> Candidates(string name)
    {
        yield return Validate(name);
        string stem = Path.GetFileNameWithoutExtension(name);
        string extension = Path.GetExtension(name);
        for (int i = 2; i < 10000; i++)
        {
            string suffix = $" ({i})";
            int length = Math.Min(255 - extension.Length - suffix.Length, stem.Length);
            if (length < 0)
                throw new PathTooLongException();
            if (length > 0 && char.IsHighSurrogate(stem[length - 1]))
                length--;
            yield return Validate(stem[..length] + suffix + extension);
        }
        throw new IOException("Слишком много файлов с одинаковым именем.");
    }
}
