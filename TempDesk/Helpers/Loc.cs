using System.Globalization;
using System.Resources;
using System.Windows.Markup;

namespace TempDesk.Helpers;

public sealed class LocExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => L.Get(key);
}

public static class L
{
    private static readonly ResourceManager Strings =
        new("TempDesk.Resources.Localization.Strings", typeof(L).Assembly);

    public static string Get(string key) =>
        Strings.GetString(key, CultureInfo.CurrentUICulture) ?? throw new MissingManifestResourceException(key);

    public static string Format(string key, params object[] values) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), values);

    public static string Files(int count)
    {
        string suffix = (count % 100) is >= 11 and <= 14 ? "FileMany" :
            (count % 10) switch { 1 => "FileOne", 2 or 3 or 4 => "FileFew", _ => "FileMany" };
        return Format("FileCount", count, Get(suffix));
    }

    public static string Size(long bytes)
    {
        string[] units = ["Bytes", "Kib", "Mib", "Gib", "Tib"];
        int unit = 0;
        double size = bytes;
        while (size >= 1024 && unit < units.Length - 1)
        {
            unit++;
            size /= 1024;
        }
        return $"{size:0.#} {Get(units[unit])}";
    }
}
