using System.Windows;
using Microsoft.Win32;
using TempDesk.Models;
using TempDesk.Services;
using TempDesk.Services.Hotkeys;
using TempDesk.Services.Settings;
using TempDesk.Services.Storage;
using TempDesk.Services.Tray;
using TempDesk.ViewModels;
using TempDesk.Views;

namespace TempDesk;

public partial class App : Application
{
    // Choose a single DPI context before WPF or the notification icon creates an HWND.
    static App() => System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);

    private SingleInstance? _instance;
    private FileStorageService? _storage;
    private SettingsService? _settings;
    private HotkeyService? _shortcut;
    private TrayService? _tray;
    private MainWindow? _window;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            _instance = new SingleInstance();
            if (!_instance.Primary)
            {
                Shutdown();
                return;
            }

            _settings = new SettingsService();
            var options = await Task.Run(_settings.Load);
            string? warning = _settings.Recovered ? "Настройки повреждены. Восстановлены безопасные значения. Проверьте режим очистки." : null;
            try { _storage = await Task.Run(() => new FileStorageService(options, _settings.StatePath)); }
            catch (Exception ex) when (options.StorageParent != AppSettings.DefaultParent &&
                                       ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                options = options with { StorageParent = AppSettings.DefaultParent, SweepOnStartup = false };
                _storage = await Task.Run(() => new FileStorageService(options, _settings.StatePath));
                warning = "Выбранная папка недоступна. Используется локальная папка по умолчанию. " + ex.Message;
            }

            ThemeService.Apply(options.Theme, options.Accent);
            _window = new MainWindow(_storage, options);
            MainWindow = _window;
            _window.Model.EditSettings += ShowSettingsAsync;
            _window.Closed += (_, _) => Shutdown();
            _instance.Listen(() => Dispatcher.InvokeAsync(_window.BringToFront));
            await _window.Model.RefreshCommand.ExecuteAsync(null);

            try
            {
                _tray = new TrayService(_window);
                _window.TrayAvailable = true;
            }
            catch (Exception ex) { warning = "Значок трея недоступен. " + ex.Message; }

            _shortcut = new HotkeyService(_window, () =>
            {
                _window.BringToFront();
                if (_window.Model.Ready) _window.Model.PasteCommand.Execute(null);
            });
            try { _shortcut.Set(options.Hotkey); }
            catch (Exception ex) { warning = ex.Message; }

            SystemEvents.UserPreferenceChanged += PreferenceChanged;
            if (warning is not null)
                _window.Model.Notify(warning, true);
            if (!options.StartHidden || !_window.TrayAvailable || _window.Model.HasNotice)
                _window.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось запустить TempDesk.\n\n{ex.Message}", "TempDesk",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private Task ShowSettingsAsync()
    {
        var vm = new SettingsViewModel(_window!.Model.Settings, _window.Model.TotalBytes, ApplySettingsAsync);
        var dialog = new SettingsWindow(vm) { Owner = _window };
        dialog.ShowDialog();
        return Task.CompletedTask;
    }

    private async Task ApplySettingsAsync(AppSettings updated)
    {
        var previous = _window!.Model.Settings;
        bool startupChanged = previous.LaunchAtLogin != updated.LaunchAtLogin;
        bool hotkeyChanged = previous.Hotkey != updated.Hotkey;
        string original = _shortcut!.Current;
        bool registered = false;
        try
        {
            if (hotkeyChanged) _shortcut.Set(updated.Hotkey);
            if (startupChanged)
            {
                StartupService.Set(updated.LaunchAtLogin);
                registered = true;
            }
            await Task.Run(() =>
            {
                _storage!.Configure(updated);
                _settings!.Save(updated);
            });
            _window.Model.UpdateSettings(updated);
            ThemeService.Apply(updated.Theme, updated.Accent);
        }
        catch
        {
            if (hotkeyChanged) _shortcut.Set(original);
            if (registered) StartupService.Set(previous.LaunchAtLogin);
            await Task.Run(() => _storage!.Configure(previous));
            throw;
        }
    }

    private void PreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (_window?.Model.Settings is { } settings &&
                (settings.Theme == Models.ThemeMode.System || ThemeService.Accent == AccentColors.SystemAccent) &&
                !_window.OwnedWindows.OfType<SettingsWindow>().Any())
                ThemeService.Apply(settings.Theme, settings.Accent);
        });
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= PreferenceChanged;
        _shortcut?.Dispose();
        _tray?.Dispose();
        _storage?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
