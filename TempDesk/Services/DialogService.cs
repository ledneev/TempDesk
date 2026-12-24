using System.Windows;
using Microsoft.Win32;
using TempDesk.Helpers;
using TempDesk.Models;
using TempDesk.Services.DragDrop;
using TempDesk.Services.Storage;
using TempDesk.ViewModels;
using TempDesk.Views;

namespace TempDesk.Services;

internal sealed class DialogService(Window owner)
{
    public DeskFile? Create(FileStorageService storage, bool paste)
    {
        var dialog = new CreateWindow(new CreateViewModel(storage, paste)) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.CreatedFile : null;
    }

    public string? Rename(string name) => PromptWindow.Rename(owner, name);

    public Choice Ask(string title, string message, string action, string? alternate = null) =>
        PromptWindow.Ask(owner, title, message, action, alternate);

    public void Inform(string message) => PromptWindow.Ask(owner, "TempDesk", message, "ОК", notice: true);

    public string? ChooseDestination(string name)
    {
        var dialog = new SaveFileDialog
        {
            Title = L.Get("SaveAs"), FileName = name,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Filter = "Все файлы|*.*", DefaultExt = Path.GetExtension(name), AddExtension = true,
            OverwritePrompt = false
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public void Drag(string[] paths) =>
        System.Windows.DragDrop.DoDragDrop(owner, FileTransfer.AsFiles(paths), DragDropEffects.Copy);
}
