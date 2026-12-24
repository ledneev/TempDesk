using Microsoft.Win32;

namespace TempDesk.Services.Settings;

internal static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static void Set(bool enabled)
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Путь к программе недоступен.");
        if (Path.GetFileName(exe).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Для настройки автозапуска запустите TempDesk.exe.");
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, true);
        if (enabled)
            key.SetValue("TempDesk", $"\"{exe}\"", RegistryValueKind.String);
        else
            key.DeleteValue("TempDesk", false);
    }
}
