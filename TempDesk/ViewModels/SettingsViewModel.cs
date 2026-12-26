using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TempDesk.Helpers;
using TempDesk.Models;
using TempDesk.Services;
using TempDesk.Services.Settings;
using TempDesk.Services.Storage;

namespace TempDesk.ViewModels;

public sealed partial class AccentOption : ObservableObject
{
    public string Id { get; }
    public string Name { get; }
    public SolidColorBrush Swatch { get; }
    [ObservableProperty] public partial bool Selected { get; set; }

    public AccentOption(string id, string name, Color color)
    {
        Id = id;
        Name = name;
        Swatch = new SolidColorBrush(color);
        Swatch.Freeze();
    }
}

public partial class SettingsViewModel : ObservableObject
{
    private readonly Func<AppSettings, Task> _save;
    public event Action? Saved;
    public string[] Modes { get; } = [L.Get("OnExit"), L.Get("WithConfirmation"), L.Get("Manual")];
    public string[] Themes { get; } = [L.Get("System"), L.Get("Light"), L.Get("Dark")];
    public AccentOption[] Accents { get; }
    public string Size { get; }
    public bool CanWarn => Mode == 0;
    public bool Ready => !Busy;
    public bool HasError => !string.IsNullOrEmpty(Error);
    public string DisplayHotkey => Hotkey.Length == 0 ? L.Get("Off") : Hotkey;
    public string Root => Path.Combine(Parent, "TempDesk");

    [ObservableProperty] public partial string Parent { get; set; }
    [ObservableProperty] public partial int Mode { get; set; }
    [ObservableProperty] public partial bool Warn { get; set; }
    [ObservableProperty] public partial bool Sweep { get; set; }
    [ObservableProperty] public partial string Delay { get; set; }
    [ObservableProperty] public partial bool ToTray { get; set; }
    [ObservableProperty] public partial bool StartHidden { get; set; }
    [ObservableProperty] public partial bool AutoStart { get; set; }
    [ObservableProperty] public partial string Hotkey { get; set; }
    [ObservableProperty] public partial int ThemeIndex { get; set; }
    [ObservableProperty] public partial string Accent { get; private set; }
    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial bool Busy { get; set; }

    private string _accentHex;
    public string AccentHex
    {
        get => _accentHex;
        set
        {
            if (SetProperty(ref _accentHex, value) && AccentColors.TryCanonical(value, out string accent) &&
                accent != AccentColors.SystemAccent)
                Accent = accent;
        }
    }

    public SettingsViewModel(AppSettings settings, long totalBytes, Func<AppSettings, Task> save)
    {
        _save = save;
        Parent = settings.StorageParent;
        Size = L.Size(totalBytes);
        Mode = (int)settings.Cleanup;
        Warn = settings.WarnOnExit;
        Delay = settings.TransferDelaySeconds.ToString(CultureInfo.InvariantCulture);
        Sweep = settings.SweepOnStartup;
        ToTray = settings.CloseToTray;
        StartHidden = settings.StartHidden;
        AutoStart = settings.LaunchAtLogin;
        Hotkey = settings.Hotkey;
        ThemeIndex = (int)settings.Theme;
        Accents = [.. AccentColors.Presets.Select(preset =>
            new AccentOption(preset.Id, L.Get(preset.NameKey), AccentColors.Resolve(preset.Id)))];
        Accent = AccentColors.IsKnown(settings.Accent) ? AccentColors.Canonical(settings.Accent) : AccentColors.Default;
        _accentHex = AccentColors.Hex(AccentColors.Resolve(Accent));
    }

    partial void OnParentChanged(string value) => OnPropertyChanged(nameof(Root));
    partial void OnModeChanged(int value) => OnPropertyChanged(nameof(CanWarn));
    partial void OnBusyChanged(bool value) => OnPropertyChanged(nameof(Ready));
    partial void OnErrorChanged(string? value) => OnPropertyChanged(nameof(HasError));
    partial void OnHotkeyChanged(string value) => OnPropertyChanged(nameof(DisplayHotkey));

    partial void OnAccentChanged(string value)
    {
        foreach (var option in Accents)
            option.Selected = option.Id == value;
    }

    [RelayCommand]
    private void PickAccent(string? id)
    {
        if (id is null || !AccentColors.TryCanonical(id, out string accent))
            return;
        Error = null;
        Accent = accent;
        // Showing the Windows swatch's current RGB must not turn it into a fixed color.
        SetProperty(ref _accentHex, AccentColors.Hex(AccentColors.Resolve(accent)), nameof(AccentHex));
    }

    [RelayCommand]
    private void DefaultFolder() => Parent = AppSettings.DefaultParent;

    [RelayCommand]
    private void OpenFolder()
    {
        try
        {
            Error = null;
            ShellService.Folder(Directory.Exists(Root) ? Root : Parent);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        Busy = true;
        Error = null;
        try
        {
            if (!int.TryParse(Delay, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) || seconds is < 0 or > 86400)
                throw new ArgumentException("Введите задержку от 0 до 86 400 секунд.");
            if (!AccentColors.TryCanonical(AccentHex, out string typed) || typed == AccentColors.SystemAccent)
                throw new ArgumentException("Укажите акцентный цвет как #RRGGBB или выберите готовый вариант.");
            var value = new AppSettings
            {
                StorageParent = LocalPaths.Normalize(Parent), Cleanup = (CleanupMode)Mode,
                WarnOnExit = Warn, SweepOnStartup = Sweep, TransferDelaySeconds = seconds,
                CloseToTray = ToTray, StartHidden = StartHidden, LaunchAtLogin = AutoStart,
                Hotkey = Hotkey, Theme = (ThemeMode)ThemeIndex, Accent = Accent
            };
            await _save(value);
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Busy = false; }
        if (!HasError)
            Saved?.Invoke();
    }
}
