namespace TempDesk.Models;

public enum CleanupMode { Automatic, Confirm, Manual }
public enum ThemeMode { System, Light, Dark }

public sealed record AppSettings
{
    public static string DefaultParent => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public string StorageParent { get; init; } = DefaultParent;
    public CleanupMode Cleanup { get; init; } = CleanupMode.Automatic;
    public bool WarnOnExit { get; init; } = true;
    public int TransferDelaySeconds { get; init; } = 120;
    public bool SweepOnStartup { get; init; } = true;
    public bool CloseToTray { get; init; }
    public bool StartHidden { get; init; }
    public bool LaunchAtLogin { get; init; }
    public string Hotkey { get; init; } = "Ctrl+Shift+V";
    public ThemeMode Theme { get; init; } = ThemeMode.System;
    public string Accent { get; init; } = "#235DDC";
}
