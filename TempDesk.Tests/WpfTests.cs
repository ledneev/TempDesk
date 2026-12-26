using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TempDesk.Models;
using TempDesk.Services.Clipboard;
using TempDesk.Services.Settings;
using TempDesk.Services.Storage;
using TempDesk.ViewModels;
using TempDesk.Views;
using ThemeMode = TempDesk.Models.ThemeMode;

namespace TempDesk.Tests;

[CollectionDefinition("WPF", DisableParallelization = true)]
public sealed class WpfCollection;

[Collection("WPF")]
public sealed class WpfTests : TempFolder
{
    [Fact]
    public Task CompiledViewsLoadInBothThemesAndPreviewUsesOnlySampleRows()
    {
        var complete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                // The Application constructor queues OnStartup, even without Run().
                // Never instantiate the production App in tests. It owns the user's real sessions.
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                string[] resources = ["Themes/Light", "Icons/Vectors", "Themes/Controls", "Themes/FileList"];
                foreach (string resource in resources)
                {
                    var uri = new Uri($"/TempDesk;component/Resources/{resource}.xaml", UriKind.Relative);
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(uri));
                }
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                var dispatcher = Dispatcher.CurrentDispatcher;
                dispatcher.InvokeAsync(async () =>
                {
                    try
                    {
                        await VerifyViews();
                        complete.SetResult();
                    }
                    catch (Exception ex) { complete.SetException(ex); }
                    finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Background); }
                });
                Dispatcher.Run();
            }
            catch (Exception ex) { complete.TrySetException(ex); }
        }) { IsBackground = true, Name = "TempDesk WPF tests" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return complete.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    private async Task VerifyViews()
    {
        using var storage = new FileStorageService(Defaults, State);
        var main = new MainWindow(storage, Defaults);
        var settings = new SettingsWindow(new SettingsViewModel(Defaults, 0, _ => Task.CompletedTask));
        var input = string.Join("\r\n", Enumerable.Range(1, 150)
            .Select(i => string.Join('\t', Enumerable.Range(1, 65).Select(j => $"{i}/{j}"))));
        var snapshot = ClipboardAnalyzer.Analyze(input);
        var vm = new CreateViewModel(storage, true, () => Task.FromResult(snapshot));
        var create = new CreateWindow(vm);
        await vm.RefreshCommand.ExecuteAsync(null);
        await main.Model.RefreshCommand.ExecuteAsync(null);
        Assert.True(main.Model.Empty);

        foreach (var theme in new[] { ThemeMode.Light, ThemeMode.Dark })
        {
            ThemeService.Apply(theme);
            var original = Assert.IsType<SolidColorBrush>(Application.Current.FindResource("PrimaryBrush")).Color;
            ThemeService.Apply(theme, "#0F766E");
            var painted = Assert.IsType<SolidColorBrush>(Application.Current.FindResource("PrimaryBrush")).Color;
            Assert.NotEqual(original, painted);
            Assert.Equal(painted, Assert.IsType<SolidColorBrush>(Application.Current.FindResource("FileExcelBrush")).Color);
            Assert.Equal(painted, Assert.IsType<SolidColorBrush>(Application.Current.FindResource("ArtBrush")).Color);
            ThemeService.Apply(theme, AccentColors.Default);
            Assert.Equal(original, Assert.IsType<SolidColorBrush>(Application.Current.FindResource("PrimaryBrush")).Color);
            Assert.Equal(Color.FromRgb(0x15, 0x84, 0x5C), Assert.IsType<SolidColorBrush>(Application.Current.FindResource("FileExcelBrush")).Color);
            foreach (var view in new Window[] { main, settings, create })
            {
                var layout = (FrameworkElement)view.Content;
                var size = new Size(view.Width, 580);
                layout.Measure(size);
                layout.Arrange(new Rect(size));
                layout.UpdateLayout();
                Assert.True(layout.ActualWidth > 0);
            }
            var preview = Assert.IsType<DataGrid>(create.FindName("GridPreview"));
            Assert.Equal(CreateViewModel.PreviewRows, preview.Items.Count);
            Assert.Equal(CreateViewModel.PreviewColumns + 1, preview.Columns.Count);
            Assert.Equal("AA", preview.Columns[27].Header);
            Assert.Equal(150, vm.PreviewTable!.RowCount);
            Assert.Equal(65, vm.PreviewTable.ColumnCount);
            Assert.True(vm.HasLimit);
            var tabs = Assert.IsType<TabControl>(settings.FindName("Tabs"));
            Assert.Equal(4, tabs.Items.Count);
            for (int i = 0; i < tabs.Items.Count; i++)
            {
                tabs.SelectedIndex = i;
                tabs.UpdateLayout();
                Assert.NotNull(tabs.SelectedContent);
            }
        }

        string source = Path.Combine(Folder, "real.txt");
        File.WriteAllText(source, "source");
        await main.Model.ImportAsync([source, source]);
        Assert.Equal(2, main.Model.Files.Length);
        Assert.True(main.Model.CanClean);
        await main.Model.PinCommand.ExecuteAsync(main.Model.Files[0]);
        Assert.True(main.Model.Files[0].Pinned);
        var temporary = main.Model.Files[1].File.Path;
        var pinned = main.Model.Files[0].File.Path;
        bool hidden = false, closed = false;
        main.HiddenToTray += () => hidden = true;
        main.Closed += (_, _) => closed = true;
        main.TrayAvailable = true;
        main.Model.UpdateSettings(Defaults with { CloseToTray = true, WarnOnExit = false });
        main.Close();
        Assert.True(hidden);
        Assert.False(closed);
        Assert.True(File.Exists(temporary));
        Assert.True(File.Exists(pinned));

        // Exercise the same exit path as the tray, without activating a real
        // foreground window or prompting a developer for input.
        main.ShowInTaskbar = false;
        main.ShowActivated = false;
        main.Opacity = 0;
        main.Show();
        await main.ExitAsync();
        Assert.True(closed);
        Assert.False(File.Exists(temporary));
        Assert.True(File.Exists(pinned));
        Assert.Equal("source", File.ReadAllText(source));
        Assert.Single(storage.List());
    }
}
