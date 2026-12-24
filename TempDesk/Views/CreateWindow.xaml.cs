using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using TempDesk.Helpers;
using TempDesk.Models;
using TempDesk.Services.Converters;
using TempDesk.ViewModels;

namespace TempDesk.Views;

public partial class CreateWindow : DialogWindow
{
    private readonly CreateViewModel _vm;
    public DeskFile? CreatedFile { get; private set; }
    protected override bool InProgress => _vm.Busy;

    public CreateWindow(CreateViewModel vm)
    {
        _vm = vm;
        InitializeComponent();
        DataContext = vm;
        vm.Created += file =>
        {
            CreatedFile = file;
            DialogResult = true;
        };
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.PreviewTable))
                RenderTable(vm.PreviewTable);
        };
        Loaded += async (_, _) =>
        {
            if (_vm.FromClipboard)
                await _vm.RefreshCommand.ExecuteAsync(null);
            FileName.Focus();
            FileName.SelectAll();
        };
    }

    private void SplitChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { SelectedIndex: >= 0 } box && _vm.SplitCommand.CanExecute(box.SelectedIndex))
            _vm.SplitCommand.Execute(box.SelectedIndex);
    }

    private void RenderTable(TableData? data)
    {
        GridPreview.ItemsSource = null;
        GridPreview.FrozenColumnCount = 0;
        GridPreview.Columns.Clear();
        if (data is null) return;
        int n = Math.Min(data.ColumnCount, CreateViewModel.PreviewColumns);
        var rows = data.Rows.Take(CreateViewModel.PreviewRows).Select((row, i) =>
        {
            var cells = new string[n + 1];
            cells[0] = (i + 1).ToString();
            for (int j = 0; j < n; j++)
            {
                string text = j < row.Length ? row[j].Text : "";
                cells[j + 1] = (text.Length > 240 ? text[..240] + "…" : text).ReplaceLineEndings(" ↵ ");
            }
            return cells;
        }).ToArray();

        for (int j = 0; j <= n; j++)
        {
            var style = new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(9, 0, 9, 0)));
            style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            if (j == 0)
            {
                style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center));
                style.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.SemiBold));
            }
            GridPreview.Columns.Add(new DataGridTextColumn
            {
                Header = j == 0 ? "" : ExcelConverter.ColumnLabel(j),
                Binding = new Binding($"[{j}]") { Mode = BindingMode.OneWay },
                ElementStyle = style, MinWidth = j == 0 ? 44 : 90,
                Width = j == 0 ? new DataGridLength(44) : n <= 5
                    ? new DataGridLength(1, DataGridLengthUnitType.Star) : new DataGridLength(135)
            });
        }
        GridPreview.FrozenColumnCount = 1;
        GridPreview.ItemsSource = rows;
    }
}
