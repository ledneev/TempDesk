using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TempDesk.Helpers;
using TempDesk.Models;
using TempDesk.Services.Clipboard;
using TempDesk.Services.Converters;
using TempDesk.Services.Storage;

namespace TempDesk.ViewModels;

public sealed record FormatOption(OutputFormat Id, string Title, string? Reason)
{
    public bool Enabled => Reason is null;
    public override string ToString() => Title;
}

public sealed partial class CreateViewModel : ObservableObject
{
    private readonly FileStorageService _storage;
    private readonly Func<Task<ClipboardContent>> _read;
    private ClipboardContent? _content;
    private string _suggested = "";
    private static readonly OutputFormat[] EmptyFormats =
        [OutputFormat.Txt, OutputFormat.Xlsx, OutputFormat.Csv, OutputFormat.Docx, OutputFormat.Md, OutputFormat.Json, OutputFormat.Custom];
    private static readonly OutputFormat[] PasteFormats =
        [OutputFormat.Txt, OutputFormat.Xlsx, OutputFormat.Csv, OutputFormat.Docx, OutputFormat.Png, OutputFormat.Jpg, OutputFormat.Md, OutputFormat.Json];

    public const int PreviewRows = 80, PreviewColumns = 60;
    public event Action<DeskFile>? Created;
    public bool FromClipboard { get; }
    public string Title => L.Get(FromClipboard ? "CreateFromClipboard" : "NewFile");
    public string SubmitLabel => L.Get(FromClipboard ? "PasteCreate" : "Create");
    public string[] Separators { get; } = [L.Get("Semicolon"), L.Get("Comma"), L.Get("Tab")];

    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string CustomExtension { get; set; } = "";
    [ObservableProperty] public partial bool PrettyJson { get; set; } = true;
    [ObservableProperty] public partial int SeparatorIndex { get; set; }
    [ObservableProperty] public partial bool Busy { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial string? Information { get; set; }
    [ObservableProperty] public partial string? Detail { get; set; }
    [ObservableProperty] public partial string? Limit { get; set; }
    [ObservableProperty] public partial string? PreviewText { get; set; }
    [ObservableProperty] public partial BitmapSource? PreviewImage { get; set; }
    [ObservableProperty] public partial TableData? PreviewTable { get; set; }
    [ObservableProperty] public partial FormatOption[] Formats { get; set; } = [];
    [ObservableProperty] public partial FormatOption? Selected { get; set; }
    public bool IsCustom => Selected?.Id == OutputFormat.Custom;
    public bool IsCsv => FromClipboard && Selected?.Id == OutputFormat.Csv;
    public bool IsJson => FromClipboard && Selected?.Id == OutputFormat.Json;
    public bool Ready => !Busy;
    public bool HasError => !string.IsNullOrEmpty(Error);
    public bool HasPreviewTable => PreviewTable is not null;
    public bool ShowText => PreviewImage is null && PreviewTable is null;
    public bool HasImage => PreviewImage is not null;
    public bool HasLimit => !string.IsNullOrEmpty(Limit);
    public string Suffix => "." + (IsCustom ? CustomExtension.TrimStart('.') : Selected?.Title.ToLowerInvariant());

    public CreateViewModel(FileStorageService storage, bool fromClipboard, Func<Task<ClipboardContent>>? read = null)
    {
        _storage = storage;
        _read = read ?? ClipboardService.ReadAsync;
        FromClipboard = fromClipboard;
        SetContent(fromClipboard ? ClipboardContent.Empty : null);
    }

    partial void OnNameChanged(string value) => SubmitCommand.NotifyCanExecuteChanged();
    partial void OnErrorChanged(string? value) => OnPropertyChanged(nameof(HasError));
    partial void OnCustomExtensionChanged(string value)
    {
        OnPropertyChanged(nameof(Suffix));
        SubmitCommand.NotifyCanExecuteChanged();
    }

    partial void OnBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(Ready));
        SubmitCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedChanged(FormatOption? value)
    {
        OnPropertyChanged(nameof(IsCustom));
        OnPropertyChanged(nameof(IsCsv));
        OnPropertyChanged(nameof(IsJson));
        OnPropertyChanged(nameof(Suffix));
        SubmitCommand.NotifyCanExecuteChanged();
        Error = null;
        Preview();
    }

    private void SetContent(ClipboardContent? content)
    {
        _content = content;
        string stem = content?.Kind switch
        {
            ClipboardKind.Image => "DefaultImage",
            ClipboardKind.Json => "DefaultData",
            ClipboardKind.Table => "DefaultTable",
            ClipboardKind.RichText => "DefaultDoc",
            ClipboardKind.Text => "DefaultText",
            _ => "DefaultFile"
        };
        if (Name == _suggested || string.IsNullOrWhiteSpace(Name))
        {
            _suggested = $"{L.Get(stem)} {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
            Name = _suggested;
        }
        Formats = (FromClipboard ? PasteFormats : EmptyFormats).Select(id =>
            new FormatOption(id, id == OutputFormat.Custom ? L.Get("Custom") : id.ToString().ToUpperInvariant(),
                content is null || content.Supports(id) ? null : L.Get(id switch
                {
                    OutputFormat.Json => "BadJson",
                    OutputFormat.Png or OutputFormat.Jpg => "NeedImage",
                    _ => "NeedText"
                }))).ToArray();
        Selected = Formats.First(f => f.Id == (content?.Recommended ?? OutputFormat.Txt));
        Preview();
    }

    private void Preview()
    {
        if (_content is null) return;
        bool table = Selected?.Id is OutputFormat.Xlsx or OutputFormat.Csv;
        bool image = Selected?.Id is OutputFormat.Png or OutputFormat.Jpg;
        PreviewImage = image ? _content.Image : null;
        PreviewTable = table ? _content.Table : null;
        string? text = _content.Text;
        PreviewText = _content.Kind == ClipboardKind.Empty ? L.Get("ClipboardEmpty") :
            text is { Length: > 6000 } ? text[..6000] + "…" : text;
        Information = L.Get(_content.Kind switch
        {
            ClipboardKind.Image => "ClipboardImage",
            ClipboardKind.Table when _content.Table?.Source == TableSource.Html => "ClipboardHtml",
            ClipboardKind.Table => "ClipboardTable",
            ClipboardKind.Json => "ClipboardJson",
            ClipboardKind.RichText => "ClipboardRich",
            ClipboardKind.Text => "ClipboardText",
            _ => "NoClipboard"
        });
        Limit = null;
        if (PreviewTable is { } data)
        {
            Detail = L.Format("RowsAndColumns", data.RowCount, data.ColumnCount);
            if (data.RowCount > PreviewRows || data.ColumnCount > PreviewColumns)
                Limit = L.Format("PreviewLimit", Math.Min(PreviewRows, data.RowCount), Math.Min(PreviewColumns, data.ColumnCount));
        }
        else if (PreviewImage is { } bitmap)
            Detail = $"{bitmap.PixelWidth} × {bitmap.PixelHeight} px";
        else
            Detail = text is null ? null : $"{text.Length:N0} зн.";
        OnPropertyChanged(nameof(HasPreviewTable));
        OnPropertyChanged(nameof(HasImage));
        OnPropertyChanged(nameof(ShowText));
        OnPropertyChanged(nameof(HasLimit));
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        Busy = true;
        Error = null;
        try
        {
            var content = await _read();
            SetContent(content);
        }
        catch (Exception ex)
        {
            SetContent(ClipboardContent.Empty);
            Error = ex.Message;
        }
        finally { Busy = false; }
    }

    private bool CanSubmit() => Ready && !string.IsNullOrWhiteSpace(Name) && Selected is { Enabled: true } &&
        (!IsCustom || !string.IsNullOrWhiteSpace(CustomExtension));

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        if (!CanSubmit()) return;
        Busy = true;
        Error = null;
        DeskFile? file = null;
        try
        {
            var options = new ConversionOptions(Selected!.Id, SeparatorIndex switch { 1 => ',', 2 => '\t', _ => ';' },
                PrettyJson, CustomExtension);
            string name = Name;
            var content = _content;
            file = await Task.Run(() => FileConversionService.Create(_storage, name, options, content));
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Busy = false; }
        if (file is not null)
            Created?.Invoke(file);
    }
}
