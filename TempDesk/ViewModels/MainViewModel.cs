using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TempDesk.Helpers;
using TempDesk.Models;
using TempDesk.Services;
using TempDesk.Services.Cleanup;
using TempDesk.Services.Clipboard;
using TempDesk.Services.DragDrop;
using TempDesk.Services.Storage;
using TempDesk.Views;

namespace TempDesk.ViewModels;

internal sealed partial class MainViewModel : ObservableObject
{
    private readonly FileStorageService _storage;
    private readonly DialogService _dialogs;
    private FileRow[] _selection = [];
    public AppSettings Settings { get; private set; }
    public event Action<Guid>? FocusFile;
    public event Func<Task>? EditSettings;
    public event Action? SelectAll;
    public bool IsDragging { get; private set; }
    public bool Ready => !Busy;
    public bool Empty => Files.Length == 0;
    public bool CanClean => Files.Any(f => !f.Pinned) && Ready;
    public string Count => L.Files(Files.Length);
    public long TotalBytes => Files.Sum(f => f.File.Size);
    public string TotalSize => L.Size(TotalBytes);
    public string Folder => _storage.Folder;
    public string FolderDisplay => Folder.Replace(AppSettings.DefaultParent, "%LOCALAPPDATA%", StringComparison.OrdinalIgnoreCase);
    public string CleanupStatus => L.Get(Settings.Cleanup switch
    {
        CleanupMode.Automatic => "CleanupAuto", CleanupMode.Confirm => "CleanupAsk", _ => "CleanupManual"
    });
    public bool HasNotice => !string.IsNullOrEmpty(Notice);
    public bool HasSelection => _selection.Length > 0;
    public bool SelectedAvailable => HasSelection && _selection.All(f => f.Available);
    public bool One => _selection.Length == 1;
    public bool OneAvailable => One && SelectedAvailable;
    public bool CanRemove => HasSelection && _selection.All(f => !f.Pinned);
    public string PinTitle => L.Get(HasSelection && _selection.All(f => f.Pinned) ? "Unpin" : "Pin");

    [ObservableProperty] public partial bool Busy { get; set; }
    [ObservableProperty] public partial FileRow[] Files { get; set; } = [];
    [ObservableProperty] public partial string? Notice { get; set; }
    [ObservableProperty] public partial bool Warning { get; set; }

    public MainViewModel(FileStorageService storage, DialogService dialogs, AppSettings settings)
    {
        _storage = storage;
        _dialogs = dialogs;
        Settings = settings;
        if (storage.SkippedSessions > 0)
            Notify($"Недоступных или повреждённых журналов сессий: {storage.SkippedSessions}. Файлы оставлены на месте.", true);
        else if (storage.StartupReport.Failed + storage.StartupReport.Deferred > 0)
            Report(storage.StartupReport);
    }

    partial void OnBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(Ready));
        OnPropertyChanged(nameof(CanClean));
    }

    partial void OnNoticeChanged(string? value) => OnPropertyChanged(nameof(HasNotice));

    partial void OnFilesChanged(FileRow[] value)
    {
        OnPropertyChanged(nameof(Empty));
        OnPropertyChanged(nameof(CanClean));
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(TotalBytes));
        OnPropertyChanged(nameof(TotalSize));
    }

    public void UpdateSelection(IEnumerable<FileRow> selection)
    {
        _selection = selection.ToArray();
        OnPropertyChanged(nameof(SelectedAvailable));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(One));
        OnPropertyChanged(nameof(OneAvailable));
        OnPropertyChanged(nameof(CanRemove));
        OnPropertyChanged(nameof(PinTitle));
    }

    public void UpdateSettings(AppSettings settings)
    {
        Settings = settings;
        OnPropertyChanged(nameof(Folder));
        OnPropertyChanged(nameof(FolderDisplay));
        OnPropertyChanged(nameof(CleanupStatus));
    }

    public void Notify(string message, bool warning = false)
    {
        Warning = warning;
        Notice = message;
    }

    [RelayCommand]
    private void Dismiss() => Notice = null;

    private async Task RunAsync(Func<Task> action, bool clear = true)
    {
        if (Busy) return;
        if (clear) Notice = null;
        Busy = true;
        try { await action(); }
        catch (Exception ex) { Notify(ex.Message, true); }
        finally { Busy = false; }
    }

    private async Task ReloadAsync(Guid? focus = null)
    {
        Files = await Task.Run(() => _storage.List().Select(f => new FileRow(f)).ToArray());
        if (focus is { } id)
            FocusFile?.Invoke(id);
    }

    [RelayCommand]
    private Task RefreshAsync() => RunAsync(() => ReloadAsync(_selection.FirstOrDefault()?.Id), false);

    [RelayCommand]
    private Task NewAsync() => CreateAsync(false);

    [RelayCommand]
    private Task PasteAsync() => CreateAsync(true);

    private Task CreateAsync(bool paste) => RunAsync(async () =>
    {
        if (_dialogs.Create(_storage, paste) is { } created)
            await ReloadAsync(created.Id);
    });

    [RelayCommand]
    private Task PreferencesAsync() => RunAsync(async () =>
    {
        if (EditSettings is not null) await EditSettings();
        await ReloadAsync();
    });

    [RelayCommand]
    private Task OpenFolderAsync() => RunAsync(() => Task.Run(() => ShellService.Folder(Folder)));

    [RelayCommand]
    private Task OpenAsync() => RunAsync(async () =>
    {
        if (!OneAvailable) return;
        string path = (await Task.Run(() => _storage.GetPaths(Ids())))[0];
        if (ShellService.NeedsConfirmation(path) &&
            _dialogs.Ask(L.Get("Open"), $"Открыть «{Path.GetFileName(path)}» в Windows? Этот тип файла может запускать программы. Продолжайте, только если доверяете источнику.",
                L.Get("Open")) != Choice.Accept)
            return;
        await Task.Run(() => ShellService.Open(path));
    });

    [RelayCommand]
    private Task RevealAsync() => RunAsync(async () =>
    {
        if (!One) return;
        string path = _selection[0].File.Path;
        await Task.Run(() => ShellService.Reveal(path));
    });

    [RelayCommand]
    private Task SaveAsAsync() => RunAsync(async () =>
    {
        if (!OneAvailable) return;
        var row = _selection[0];
        if (_dialogs.ChooseDestination(row.File.Name) is not { } target) return;
        await Task.Run(() => _storage.Export(row.Id, target));
        Notify($"Копия сохранена: {target}");
    });

    [RelayCommand]
    private Task RenameAsync() => RunAsync(async () =>
    {
        if (!OneAvailable) return;
        var row = _selection[0];
        if (_dialogs.Rename(row.File.Name) is not { } name) return;
        var renamed = await Task.Run(() => _storage.Rename(row.Id, name));
        await ReloadAsync(renamed.Id);
    });

    [RelayCommand]
    private Task PinAsync(FileRow? row) => RunAsync(async () =>
    {
        FileRow[] rows = row is null ? _selection : [row];
        bool pin = rows.Any(r => !r.Pinned);
        try
        {
            await Task.Run(() =>
            {
                foreach (var item in rows)
                    _storage.SetPin(item.Id, pin);
            });
        }
        finally { await ReloadAsync(rows.FirstOrDefault()?.Id); }
    });

    [RelayCommand]
    private Task CopyAsync() => TransferAsync(false, false);

    [RelayCommand]
    private Task CopyPathAsync() => TransferAsync(false, true);

    public Task DragAsync() => TransferAsync(true, false);

    private Task TransferAsync(bool drag, bool pathOnly) => RunAsync(async () =>
    {
        if (!SelectedAvailable) return;
        Guid[] ids = Ids();
        int delay = Settings.TransferDelaySeconds;
        string[] paths = await Task.Run(() => _storage.GetPaths(ids, pathOnly ? null : delay));
        if (drag)
        {
            IsDragging = true;
            try { _dialogs.Drag(paths); }
            finally
            {
                IsDragging = false;
                await Task.Run(() => _storage.GetPaths(ids, delay));
            }
        }
        else
        {
            await ClipboardService.CopyAsync(pathOnly ? FileTransfer.AsPaths(paths) : FileTransfer.AsFiles(paths));
            Notify(pathOnly ? "Путь скопирован." : $"Скопировано в буфер: {L.Files(paths.Length)}.");
        }
    });

    private Guid[] Ids() => _selection.Select(f => f.Id).ToArray();

    [RelayCommand]
    private void All() => SelectAll?.Invoke();

    [RelayCommand]
    private Task RemoveAsync() => CleanAsync(false);

    [RelayCommand]
    private Task ClearAsync() => CleanAsync(true);

    private Task CleanAsync(bool all) => RunAsync(async () =>
    {
        var ids = (all ? Files : _selection).Where(f => !f.Pinned).Select(f => f.Id).ToHashSet();
        if (ids.Count == 0) return;
        string message = $"Удалить без корзины {L.Files(ids.Count)}? Закреплённые файлы и исходные копии останутся на месте.";
        if (_dialogs.Ask(L.Get(all ? "ClearFiles" : "Delete"), message, L.Get("Delete")) != Choice.Accept)
            return;
        Report(await Task.Run(() => _storage.Clean(ids)));
        await ReloadAsync();
    });

    public Task ImportAsync(string[] paths) => RunAsync(async () =>
    {
        if (IsDragging || paths.Length == 0) return;
        Guid? last = null;
        var problems = new List<string>();
        await Task.Run(() =>
        {
            foreach (string path in paths)
            {
                try { last = _storage.Import(path).Id; }
                catch (Exception ex) { problems.Add($"{Path.GetFileName(path)} — {ex.Message}"); }
            }
        });
        if (problems.Count != 0)
            Notify($"Не скопировано: {problems.Count}. {problems[0]}", true);
        await ReloadAsync(last);
    });

    private void Report(CleanupReport report)
    {
        var parts = new List<string>();
        if (report.Deleted > 0) parts.Add($"Удалено: {report.Deleted}.");
        if (report.Deferred > 0) parts.Add($"Отложено после передачи: {report.Deferred}.");
        if (report.Failed > 0) parts.Add($"Занято или недоступно: {report.Failed}. Повторим при следующей очистке.");
        if (parts.Count > 0) Notify(string.Join(" ", parts), report.Failed > 0);
    }

    public async Task RetryAsync()
    {
        if (Busy || !Files.Any(f => f.Scheduled)) return;
        await RunAsync(async () =>
        {
            var report = await Task.Run(() => _storage.Retry(DateTimeOffset.UtcNow));
            if (report.Deleted == 0) return;
            Report(report);
            await ReloadAsync();
        }, false);
    }

    public async Task<bool> ExitAsync()
    {
        if (Busy) return false;
        Busy = true;
        try
        {
            int count = Files.Count(f => !f.Pinned && f.File.Current);
            bool clean = Settings.Cleanup != CleanupMode.Manual;
            if (count > 0 && clean && (Settings.WarnOnExit || Settings.Cleanup == CleanupMode.Confirm))
            {
                bool ask = Settings.Cleanup == CleanupMode.Confirm;
                Choice choice = _dialogs.Ask("Завершить TempDesk?",
                    $"Во временной папке {L.Files(count)}. При очистке они будут удалены без корзины. Закреплённые файлы сохранятся.",
                    L.Get("CleanExit"), ask ? L.Get("KeepExit") : null);
                if (choice == Choice.Cancel) return false;
                clean = choice == Choice.Accept;
            }
            var report = await Task.Run(() => _storage.Finish(clean));
            if (report.Failed > 0 || report.Deferred > 0)
            {
                Report(report);
                _dialogs.Inform(Notice + "\n\nФайлы останутся на диске до следующей безопасной очистки.");
            }
            return true;
        }
        catch (Exception ex)
        {
            return _dialogs.Ask("Не удалось завершить очистку",
                "Часть файлов может остаться на диске. Проверьте папку хранения.\n\n" + ex.Message,
                "Всё равно выйти") == Choice.Accept;
        }
        finally { Busy = false; }
    }
}
