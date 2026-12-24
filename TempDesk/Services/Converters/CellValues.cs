using System.Globalization;
using System.Text.RegularExpressions;

namespace TempDesk.Services.Converters;

internal static partial class CellValues
{
    [GeneratedRegex(@"^-?(?:0|[1-9][0-9]*)(?:[.,][0-9]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    public static bool TryNumber(string text, out double value, out int fraction)
    {
        value = 0;
        fraction = 0;
        if (text.Length is 0 or > 18 || !Number().IsMatch(text) || text.Count(char.IsAsciiDigit) > 15)
            return false;
        int split = text.IndexOfAny(['.', ',']);
        if (split >= 0)
        {
            fraction = text.Length - split - 1;
            // "1,234" can be a decimal or a thousands group. Keep the original.
            int whole = split - (text[0] == '-' ? 1 : 0);
            if (fraction == 3 && whole <= 3 && text[text[0] == '-' ? 1 : 0] != '0')
                return false;
        }
        return double.TryParse(text.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value) && !(value == 0 && text.StartsWith('-'));
    }

    public static string ProtectCsv(string value)
    {
        var trimmed = value.AsSpan().TrimStart();
        while (!trimmed.IsEmpty && trimmed[0] is '\uFEFF' or '\u200B')
            trimmed = trimmed[1..].TrimStart();
        if (trimmed.IsEmpty)
            return value;
        bool risky = trimmed[0] is '=' or '+' or '-' or '@' or '＝' or '＋' or '－' or '＠';
        return risky && !TryNumber(value, out _, out _) ? "'" + value : value;
    }
}
