using System.Text.Json;
using TempDesk.Models;
using TempDesk.Services.Storage;

namespace TempDesk.Services.Settings;

public sealed class SettingsService
{
    public string StatePath { get; }
    public string SettingsPath => Path.Combine(StatePath, "settings.json");
    public bool Recovered { get; private set; }

    public SettingsService(string? appData = null) =>
        StatePath = LocalPaths.Root(appData ?? AppSettings.DefaultParent);

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return new AppSettings();
            var value = JsonStore.Read<AppSettings>(SettingsPath);
            Validate(value);
            return value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            // Do not trigger deletion based on guesses about a damaged configuration.
            Recovered = true;
            return new AppSettings { Cleanup = CleanupMode.Confirm, SweepOnStartup = false };
        }
    }

    public void Save(AppSettings value)
    {
        Validate(value);
        JsonStore.Write(SettingsPath, value);
        Recovered = false;
    }

    private static void Validate(AppSettings value)
    {
        LocalPaths.Normalize(value.StorageParent);
        if (!Enum.IsDefined(value.Cleanup) || !Enum.IsDefined(value.Theme) ||
            !AccentColors.IsKnown(value.Accent) ||
            value.TransferDelaySeconds is < 0 or > 86400 || value.Hotkey is null or { Length: > 64 })
            throw new ArgumentException("Некорректные параметры TempDesk.");
    }
}
