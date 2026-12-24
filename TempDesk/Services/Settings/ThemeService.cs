using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using ThemeMode = TempDesk.Models.ThemeMode;

namespace TempDesk.Services.Settings;

internal static class ThemeService
{
    internal static bool IsDark { get; private set; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    public static void Apply(ThemeMode mode)
    {
        bool dark = mode == ThemeMode.Dark;
        if (mode == ThemeMode.System)
        {
            try
            {
                dark = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 1) is 0;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { }
        }
        IsDark = dark;
        string palette = dark ? "Dark" : "Light";
        Application.Current.Resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"/TempDesk;component/Resources/Themes/{palette}.xaml", UriKind.Relative)
        };
        foreach (Window window in Application.Current.Windows)
            UpdateFrame(window);
    }

    public static void UpdateFrame(Window window)
    {
        nint handle = new WindowInteropHelper(window).Handle;
        if (handle == 0) return;
        int dark = IsDark ? 1 : 0, rounded = 2;
        _ = DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        _ = DwmSetWindowAttribute(handle, 33, ref rounded, sizeof(int));
    }
}
