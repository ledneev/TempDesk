using TempDesk.Helpers;
using TempDesk.Models;

namespace TempDesk.ViewModels;

public sealed class FileRow(DeskFile file)
{
    public DeskFile File { get; } = file;
    public Guid Id => File.Id;
    public string Name => string.IsNullOrEmpty(File.Stem) ? File.Name : File.Stem;
    public string Kind => File.Extension.Length == 0 ? "—" : File.Extension;
    public string Size => File.Available ? L.Size(File.Size) : "—";
    public string Created => File.Created.Date == DateTime.Today
        ? File.Created.ToString("HH:mm:ss") : File.Created.ToString("dd.MM.yy HH:mm");
    public string ToolTip
    {
        get
        {
            string? status = File.Problem ?? (Scheduled ? L.Get("Pending") : Preserved ? L.Get("Preserved") : null);
            return status is null ? File.Path : status + Environment.NewLine + File.Path;
        }
    }
    public bool Pinned => File.Pinned;
    public bool Available => File.Available;
    public bool Scheduled => File.Pending;
    public bool Preserved => !File.Current && !File.Pinned && !File.Pending;
    public string PinAction => L.Get(File.Pinned ? "Unpin" : "Pin");
    public string Mark => Kind switch
    {
        "XLSX" or "XLS" or "ODS" => "X",
        "DOCX" or "DOC" or "ODT" => "W",
        "CSV" => "CSV",
        "JSON" => "{ }",
        "MD" => "M↓",
        "JPG" or "PNG" or "JPEG" or "GIF" or "BMP" or "WEBP" => "IMG",
        "TXT" => "TXT",
        "PDF" => "PDF",
        _ => Kind.Length > 3 ? Kind[..3] : Kind
    };
    public string Color => Mark switch
    {
        "X" or "CSV" => "#15845C", "W" => "#316ACD", "{ }" => "#B16513",
        "IMG" => "#8555C5", "PDF" => "#CE4854", "M↓" => "#0C829C", _ => "#617592"
    };
}
