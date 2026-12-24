using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Input;
using TempDesk.Models;
using TempDesk.Services.Clipboard;
using TempDesk.Services.DragDrop;
using TempDesk.Services.Hotkeys;
using TempDesk.Services.Storage;
using TempDesk.ViewModels;

namespace TempDesk.Tests;

public sealed class WindowsIntegrationTests : TempFolder
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint DragQueryFileW(nint drop, uint index, StringBuilder? file, uint length);

    [DllImport("ole32.dll")]
    private static extern void ReleaseStgMedium(ref STGMEDIUM medium);

    private static Task Sta(Action action)
    {
        var result = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { action(); result.SetResult(); }
            catch (Exception ex) { result.SetException(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task.WaitAsync(TimeSpan.FromSeconds(15));
    }

    [Fact]
    public Task FileDropContainsRealWindowsHDropPathsAndCopyEffect() => Sta(() =>
    {
        using var storage = new FileStorageService(Defaults, State);
        var first = storage.Create("Отчёт 1.txt", s => s.WriteByte(42));
        var second = storage.Create("東京.txt", s => s.WriteByte(43));
        string[] paths = [first.Path, second.Path];
        var data = FileTransfer.AsFiles(paths);
        Assert.True(data.GetDataPresent(DataFormats.FileDrop, false));
        Assert.Equal(paths, FileTransfer.Extract(data));
        Assert.Empty(FileTransfer.Extract(FileTransfer.AsPaths(paths)));
        Assert.True(data.TryGetData("Preferred DropEffect", false, out MemoryStream? effect));
        Assert.Equal((int)DragDropEffects.Copy, BitConverter.ToInt32(effect!.ToArray()));
        var native = (System.Runtime.InteropServices.ComTypes.IDataObject)data;
        var format = new FORMATETC
        {
            cfFormat = 15, // CF_HDROP
            dwAspect = DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            tymed = TYMED.TYMED_HGLOBAL
        };
        native.GetData(ref format, out var medium);
        try
        {
            Assert.Equal(2u, DragQueryFileW(medium.unionmember, uint.MaxValue, null, 0));
            for (uint i = 0; i < paths.Length; i++)
            {
                var path = new StringBuilder(1024);
                Assert.True(DragQueryFileW(medium.unionmember, i, path, (uint)path.Capacity) > 0);
                Assert.Equal(paths[i], path.ToString());
                Assert.True(File.Exists(path.ToString()));
            }
        }
        finally { ReleaseStgMedium(ref medium); }
    });

    [Fact]
    public Task ShortcutsRequireModifiersAndCannotStealOrdinaryPasteOrCopy() => Sta(() =>
    {
        Assert.Equal("Ctrl+Shift+V", HotkeyService.Describe(Key.V, ModifierKeys.Control | ModifierKeys.Shift));
        Assert.Throws<ArgumentException>(() => HotkeyService.Describe(Key.V, ModifierKeys.Control));
        Assert.Throws<ArgumentException>(() => HotkeyService.Describe(Key.C, ModifierKeys.Control));
        Assert.Throws<ArgumentException>(() => HotkeyService.Describe(Key.K, ModifierKeys.None));
        Assert.Throws<ArgumentException>(() => HotkeyService.Describe(Key.X, ModifierKeys.Shift));
    });

    [Fact]
    public async Task ClipboardWorkflowIsOnDemandAndUsesTheDisplayedSnapshot()
    {
        using var storage = new FileStorageService(Defaults, State);
        int reads = 0;
        var vm = new CreateViewModel(storage, true, () =>
        {
            reads++;
            return Task.FromResult(ClipboardAnalyzer.Analyze(reads == 1 ? "Код\tЦена\r\n012\t10,5" : "another text"));
        });
        Assert.Equal(0, reads);
        Assert.False(vm.SubmitCommand.CanExecute(null));
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(OutputFormat.Xlsx, vm.Selected?.Id);
        Assert.Equal(2, vm.PreviewTable?.RowCount);
        Assert.Equal(2, vm.PreviewTable?.ColumnCount);
        Assert.False(vm.Formats.Single(o => o.Id == OutputFormat.Png).Enabled);
        Assert.False(vm.Formats.Single(o => o.Id == OutputFormat.Json).Enabled);
        vm.Name = "Склад";
        Assert.True(vm.SubmitCommand.CanExecute(null));
        await vm.SubmitCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        var created = Assert.Single(storage.List());
        Assert.Equal("Склад.xlsx", created.Name);
        Assert.Equal(1, reads);
        using var xlsx = new ClosedXML.Excel.XLWorkbook(created.Path);
        Assert.Equal("012", xlsx.Worksheet(1).Cell("A2").GetText());
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(2, reads);
        Assert.Equal("Склад", vm.Name);
        Assert.Equal(OutputFormat.Txt, vm.Selected?.Id);
    }
}
