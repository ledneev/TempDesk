using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TempDesk.Models;
using TempDesk.Services.Clipboard;
using TempDesk.Services.Converters;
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

    [DllImport("user32.dll")]
    private static extern bool OpenClipboard(nint owner);

    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();

    // This test must never replace a developer's real clipboard or run on a self-hosted machine.
    private sealed class HostedClipboardFactAttribute : FactAttribute
    {
        public HostedClipboardFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
                Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted")
                Skip = "Native clipboard writes run only on a disposable GitHub-hosted Windows runner.";
        }
    }

    [HostedClipboardFact]
    public Task NativeClipboardRoundTripOnDisposableRunner() => Sta(() =>
    {
        static ClipboardContent Read() => ClipboardService.ReadAsync().WaitAsync(TimeSpan.FromSeconds(4)).GetAwaiter().GetResult();
        try
        {
            Clipboard.Clear();
            Assert.Equal(ClipboardKind.Empty, Read().Kind);
            const string tsv = "Имя\tКод\tЦена\r\nКнига\t00123\t9,50\r\nТест\t=1+2\t55";
            Clipboard.SetText(tsv);
            var data = Read();
            Assert.Equal(tsv, data.Text);
            Assert.Equal(3, data.Table!.RowCount);
            Assert.Equal(3, data.Table.ColumnCount);
            using var book = new MemoryStream();
            FileConversionService.Write(book, new(OutputFormat.Xlsx), data);
            book.Position = 0;
            using var opened = new ClosedXML.Excel.XLWorkbook(book);
            Assert.Equal("00123", opened.Worksheet(1).Cell("B2").GetText());
            Assert.False(opened.Worksheet(1).Cell("B3").HasFormula);

            var html = new DataObject();
            const string markup = "<html><body><!--StartFragment--><table><tr><td>Япония</td><td>東京</td></tr></table><!--EndFragment--></body></html>";
            html.SetData(DataFormats.Html, new MemoryStream(Encoding.UTF8.GetBytes(markup + "\0")));
            html.SetText("fallback");
            Clipboard.SetDataObject(html, true);
            var table = Read().Table!;
            Assert.Equal(TableSource.Html, table.Source);
            Assert.Equal("東京", table.Rows[0][1].Text);

            html.SetData(DataFormats.Html, new MemoryStream(Encoding.UTF8.GetBytes(markup + "\0")));
            html.SetData("PNG", new MemoryStream([0, 1, 2, 3]));
            Clipboard.SetDataObject(html, true);
            Assert.Equal("東京", Read().Table!.Rows[0][1].Text);

            var image = BitmapSource.Create(5, 5, 96, 96, PixelFormats.Bgr32, null, new byte[100], 20);
            image.Freeze();
            Clipboard.SetImage(image);
            Assert.Equal(5, Read().Image!.PixelWidth);
            var png = new DataObject();
            using var stream = new MemoryStream();
            ImageConverter.Write(stream, image, false);
            stream.Position = 0;
            png.SetData("PNG", stream);
            Clipboard.SetDataObject(png, true);
            Assert.Equal(5, Read().Image!.PixelWidth);

            Clipboard.SetText("{\"ok\":true}");
            using var owner = new HwndSource(new HwndSourceParameters("Clipboard lock")
            {
                ParentWindow = new nint(-3), // HWND_MESSAGE
                WindowStyle = 0
            });
            Assert.True(OpenClipboard(owner.Handle));
            Task<ClipboardContent> pending;
            try
            {
                pending = ClipboardService.ReadAsync();
                Thread.Sleep(100);
                Assert.False(pending.IsCompleted);
            }
            finally { CloseClipboard(); }
            Assert.Equal(OutputFormat.Json, pending.GetAwaiter().GetResult().Recommended);
            var paths = new[] { typeof(WindowsIntegrationTests).Assembly.Location, typeof(ClipboardService).Assembly.Location };
            ClipboardService.CopyAsync(FileTransfer.AsFiles(paths)).GetAwaiter().GetResult();
            Assert.Equal(paths, Clipboard.GetFileDropList().Cast<string>());
        }
        finally { Clipboard.Clear(); }
    });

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
    public void BrokenCompanionImageCannotBlockATableOrMasqueradeAsEmptyClipboard()
    {
        const string html = "<table><tr><td>0004</td><td>Казань</td></tr></table>";
        byte[] oversized = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82,
            0, 0, 0x27, 0x10, 0, 0, 0x27, 0x10]; // 10,000 by 10,000 pixels
        foreach (var bytes in new[] { oversized, "not a PNG"u8.ToArray() })
        {
            var content = ClipboardService.AnalyzeSnapshot(null, html, bytes);
            Assert.Equal(OutputFormat.Xlsx, content.Recommended);
            Assert.Equal("0004", content.Table!.Rows[0][0].Text);
            Assert.Null(content.Image);
            Assert.Equal("Текст", ClipboardService.AnalyzeSnapshot("Текст", null, bytes).Text);
            Assert.Throws<InvalidDataException>(() => ClipboardService.AnalyzeSnapshot(null, null, bytes));
        }
        var error = Assert.Throws<InvalidDataException>(() => ClipboardService.AnalyzeSnapshot(null, null, oversized));
        Assert.Contains("64", error.Message);
    }

    [Fact]
    public void NativeTextStopsAtTheFirstTerminatorEvenWithTrailingAllocationPadding()
    {
        const string visible = "ĀΩЮファイル🔥";
        const string padded = visible + "\0unrelated\0\0";
        Assert.Equal(visible, ClipboardService.ReadUnicode(Encoding.Unicode.GetBytes(padded)));
        Assert.Equal(visible, ClipboardService.ReadUnicode(Encoding.Unicode.GetBytes(visible)));
        Assert.Equal(visible, ClipboardService.Utf8(Encoding.UTF8.GetBytes(padded)));
        Assert.Equal(visible, ClipboardService.Utf8(Encoding.UTF8.GetBytes("\uFEFF" + visible)));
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
    public async Task SwitchingToExcelAndOverridingTheDelimiterUsesTheVisibleColumns()
    {
        using var storage = new FileStorageService(Defaults, State);
        var vm = new CreateViewModel(storage, true, () => Task.FromResult(ClipboardAnalyzer.Analyze("10,25")));
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(OutputFormat.Txt, vm.Selected?.Id);
        vm.Selected = vm.Formats.Single(f => f.Id == OutputFormat.Xlsx);
        Assert.Equal(1, vm.PreviewTable?.ColumnCount);
        Assert.True(vm.CanSplit);
        await vm.SplitCommand.ExecuteAsync(2);
        Assert.Equal(2, vm.PreviewTable?.ColumnCount);
        await vm.SubmitCommand.ExecuteAsync(null);
        using var xlsx = new ClosedXML.Excel.XLWorkbook(Assert.Single(storage.List()).Path);
        Assert.Equal(10, xlsx.Worksheet(1).Cell("A1").GetDouble());
        Assert.Equal(25, xlsx.Worksheet(1).Cell("B1").GetDouble());
    }

    [Fact]
    public async Task ManualInputParseErrorCannotWriteAnIncorrectFile()
    {
        using var storage = new FileStorageService(Defaults, State);
        var vm = new CreateViewModel(storage, true, () => Task.FromResult(ClipboardAnalyzer.Analyze("a,\"unclosed")));
        await vm.RefreshCommand.ExecuteAsync(null);
        vm.Selected = vm.Formats.Single(f => f.Id == OutputFormat.Csv);
        await vm.SplitCommand.ExecuteAsync(2);
        Assert.True(vm.HasError);
        Assert.False(vm.SubmitCommand.CanExecute(null));
        await vm.SplitCommand.ExecuteAsync(4);
        Assert.False(vm.HasError);
        Assert.True(vm.SubmitCommand.CanExecute(null));
        Assert.Equal(1, vm.PreviewTable!.ColumnCount);
    }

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
