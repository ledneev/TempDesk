using System.Collections.Specialized;
using System.Windows;

namespace TempDesk.Services.DragDrop;

internal static class FileTransfer
{
    public static DataObject AsFiles(IEnumerable<string> paths)
    {
        var list = new StringCollection();
        foreach (string path in paths)
        {
            if (!Path.IsPathFullyQualified(path))
                throw new ArgumentException("Для передачи нужен абсолютный путь.");
            list.Add(path);
        }
        if (list.Count == 0)
            throw new InvalidOperationException("Сначала выберите файлы.");
        var data = new DataObject();
        data.SetFileDropList(list);
        data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)));
        return data;
    }

    public static DataObject AsPaths(IEnumerable<string> paths) =>
        new(DataFormats.UnicodeText, string.Join(Environment.NewLine, paths));

    public static string[] Extract(IDataObject data) =>
        data.GetDataPresent(DataFormats.FileDrop, false) &&
        data.TryGetData(DataFormats.FileDrop, false, out string[]? files) ? files : [];
}
