using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using TempDesk.Helpers;
using TempDesk.Services.Hotkeys;
using TempDesk.Services.Settings;
using TempDesk.ViewModels;

namespace TempDesk.Views;

public partial class SettingsWindow : DialogWindow
{
    private readonly SettingsViewModel _vm;
    protected override bool InProgress => _vm.Busy;

    public SettingsWindow(SettingsViewModel vm)
    {
        _vm = vm;
        InitializeComponent();
        DataContext = vm;
        var originalTheme = (Models.ThemeMode)vm.ThemeIndex;
        string originalAccent = vm.Accent;
        vm.Saved += () => DialogResult = true;
        vm.PropertyChanged += (_, e) =>
        {
            if ((e.PropertyName == nameof(vm.ThemeIndex) && vm.ThemeIndex >= 0) ||
                e.PropertyName == nameof(vm.Accent))
                ThemeService.Apply((Models.ThemeMode)vm.ThemeIndex, vm.Accent);
        };
        Closed += (_, _) =>
        {
            if (DialogResult != true)
                ThemeService.Apply(originalTheme, originalAccent);
        };
    }

    private void ChooseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = L.Get("StorageLocation"), InitialDirectory = _vm.Parent };
        if (dialog.ShowDialog(this) == true)
            _vm.Parent = dialog.FolderName;
    }

    private void CaptureShortcut(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.Tab or Key.Escape or Key.Enter) return;
        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift)
            return;
        try
        {
            _vm.Error = null;
            _vm.Hotkey = key is Key.Back or Key.Delete ? "" : HotkeyService.Describe(key, Keyboard.Modifiers);
        }
        catch (Exception ex) { _vm.Error = ex.Message; }
    }
}
