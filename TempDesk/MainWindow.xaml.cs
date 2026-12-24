using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TempDesk.Models;
using TempDesk.Services;
using TempDesk.Services.DragDrop;
using TempDesk.Services.Settings;
using TempDesk.Services.Storage;
using TempDesk.ViewModels;

namespace TempDesk;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _retry = new() { Interval = TimeSpan.FromSeconds(30) };
    private Point? _dragStart;
    private FileRow? _delayedSelect;
    private bool _canClose, _finishing;
    internal MainViewModel Model { get; }
    internal bool TrayAvailable { get; set; }
    internal event Action? HiddenToTray;

    public MainWindow(FileStorageService storage, AppSettings settings)
    {
        InitializeComponent();
        Model = new MainViewModel(storage, new DialogService(this), settings);
        DataContext = Model;
        FileList.ContextMenu.DataContext = Model;
        Model.FocusFile += id =>
        {
            if (Model.Files.FirstOrDefault(r => r.Id == id) is not { } target) return;
            FileList.SelectedItem = target;
            FileList.ScrollIntoView(target);
            FileList.Focus();
        };
        Model.SelectAll += FileList.SelectAll;
        SourceInitialized += (_, _) => ThemeService.UpdateFrame(this);
        _retry.Tick += async (_, _) => await Model.RetryAsync();
        _retry.Start();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        bool maximized = WindowState == WindowState.Maximized;
        Frame.Margin = maximized ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
        MaxIcon.Data = (Geometry)FindResource(maximized ? "iRestore" : "iMaximize");
    }

    internal void BringToFront()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Window active = OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible) ?? this;
        active.Activate();
        active.Focus();
    }

    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_canClose) return;
        e.Cancel = true;
        if (_finishing || Model.Busy) return;
        if (TrayAvailable && Model.Settings.CloseToTray)
        {
            Hide();
            HiddenToTray?.Invoke();
            return;
        }
        Dispatcher.InvokeAsync(ExitAsync);
    }

    internal async Task ExitAsync()
    {
        if (_finishing || Model.Busy) return;
        _finishing = true;
        try
        {
            if (!IsVisible && Model.Files.Any(f => !f.Pinned))
                BringToFront();
            if (!await Model.ExitAsync()) return;
            _canClose = true;
            _retry.Stop();
            Close();
        }
        finally { _finishing = false; }
    }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Handled || Keyboard.FocusedElement is TextBoxBase || Model.Busy) return;
        ICommand? command = (Keyboard.Modifiers, e.Key) switch
        {
            (ModifierKeys.Control, Key.N) => Model.NewCommand,
            (ModifierKeys.Control, Key.V) => Model.PasteCommand,
            (ModifierKeys.Control, Key.A) => Model.AllCommand,
            (ModifierKeys.Control, Key.C) => Model.CopyCommand,
            (ModifierKeys.None, Key.Delete) => Model.RemoveCommand,
            (ModifierKeys.None, Key.F2) => Model.RenameCommand,
            (ModifierKeys.None, Key.F5) => Model.RefreshCommand,
            (ModifierKeys.None, Key.Enter) when Keyboard.FocusedElement is not ButtonBase => Model.OpenCommand,
            _ => null
        };
        if (command is null) return;
        e.Handled = true;
        if (!e.IsRepeat && command.CanExecute(null)) command.Execute(null);
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Model.UpdateSelection(FileList.SelectedItems.Cast<FileRow>());

    private void ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is ScrollViewer viewport)
            Headings.Margin = new Thickness(18, 0,
                18 + Math.Max(0, viewport.ActualWidth - viewport.ViewportWidth), 0);
    }

    private static FileRow? RowAt(object? source)
    {
        for (var element = source as DependencyObject; element is Visual; element = VisualTreeHelper.GetParent(element))
        {
            if (element is ButtonBase or ScrollBar) return null;
            if (element is ListBoxItem item) return item.DataContext as FileRow;
        }
        return null;
    }

    private void PointerDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = null;
        _delayedSelect = null;
        if (RowAt(e.OriginalSource) is not { } row || Model.Busy) return;
        if (e.ClickCount == 2 && Keyboard.Modifiers == ModifierKeys.None)
        {
            FileList.SelectedItem = row;
            Model.OpenCommand.Execute(null);
            e.Handled = true;
            return;
        }
        _dragStart = e.GetPosition(FileList);
        if (FileList.SelectedItems.Count > 1 && FileList.SelectedItems.Contains(row) &&
            Keyboard.Modifiers == ModifierKeys.None)
        {
            _delayedSelect = row;
            e.Handled = true;
        }
    }

    private void PointerUp(object sender, MouseButtonEventArgs e)
    {
        if (_delayedSelect is not null)
        {
            FileList.UnselectAll();
            FileList.SelectedItem = _delayedSelect;
        }
        _dragStart = null;
        _delayedSelect = null;
    }

    private async void PointerMove(object sender, MouseEventArgs e)
    {
        if (_dragStart is not { } start || e.LeftButton != MouseButtonState.Pressed || Model.Busy)
            return;
        var delta = start - e.GetPosition(FileList);
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        _dragStart = null;
        _delayedSelect = null;
        Mouse.Capture(null);
        await Model.DragAsync();
    }

    private void RightClick(object sender, MouseButtonEventArgs e)
    {
        if (RowAt(e.OriginalSource) is not { } row) return;
        if (!FileList.SelectedItems.Contains(row))
        {
            FileList.UnselectAll();
            FileList.SelectedItem = row;
        }
    }

    private void MenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (!Model.HasSelection || Model.Busy || (e.CursorLeft >= 0 && RowAt(e.OriginalSource) is null))
            e.Handled = true;
    }

    private void ShowMenu(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: FileRow row } button || Model.Busy) return;
        if (!FileList.SelectedItems.Contains(row))
        {
            FileList.UnselectAll();
            FileList.SelectedItem = row;
        }
        var menu = FileList.ContextMenu;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private bool CanAccept(DragEventArgs e) => !Model.Busy && !Model.IsDragging &&
        e.AllowedEffects.HasFlag(DragDropEffects.Copy) && e.Data.GetDataPresent(DataFormats.FileDrop, false);

    private void OnDragOver(object sender, DragEventArgs e)
    {
        bool allow = CanAccept(e);
        e.Effects = allow ? DragDropEffects.Copy : DragDropEffects.None;
        DropCover.Visibility = allow ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }

    private void OnDragLeave(object sender, DragEventArgs e) => DropCover.Visibility = Visibility.Collapsed;

    private async void OnDrop(object sender, DragEventArgs e)
    {
        DropCover.Visibility = Visibility.Collapsed;
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        try
        {
            if (!CanAccept(e)) return;
            var files = FileTransfer.Extract(e.Data);
            if (files.Length == 0) return;
            e.Effects = DragDropEffects.Copy;
            await Model.ImportAsync(files);
        }
        catch (Exception ex) { Model.Notify(ex.Message, true); }
    }
}
