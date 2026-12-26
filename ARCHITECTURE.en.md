# TempDesk architecture

[Русский](ARCHITECTURE.md) · **English**

## Application boundaries

TempDesk runs as a single local WPF process on .NET 10. View models coordinate user actions. Services read the clipboard, write documents, and manage files. The app needs no server or database and makes no network API calls.

| Area | Responsibility |
| --- | --- |
| `App.xaml.cs` | Enforces a single instance, loads settings, starts storage, and connects the tray, global shortcut, and theme changes. |
| `MainWindow.xaml` and `Views/` | Define layouts and dialogs. Handle keyboard input, selection, and the drag threshold. |
| `ViewModels/` | Provide commands and observable properties through CommunityToolkit.Mvvm. `MainViewModel` coordinates the list, `CreateViewModel` holds the snapshot and conversion options, and `SettingsViewModel` edits a copy of the settings. |
| `Models/` | Define immutable data models including `AppSettings`, `ClipboardContent`, `TableData`, `ConversionOptions`, and `DeskFile`. |
| `Services/Clipboard/` | Capture supported Windows clipboard formats and analyze HTML, RTF, CSV, and TSV. |
| `Services/Converters/` | Select a converter and write to the supplied stream. The storage service chooses the path. |
| `Services/Storage/` and `Services/Cleanup/` | Maintain session journals, validate names and file identity, move and delete files, and retry pending operations. |
| `Services/DragDrop/`, `ShellService`, and `DialogService` | Handle FileDrop, launching associated applications, File Explorer, and dialogs. |
| `Services/Hotkeys/` and `Services/Tray/` | Use `RegisterHotKey` through `HwndSource` and the Windows Forms `NotifyIcon`. |
| `Services/Settings/` | Save JSON, select a palette, and optionally register launch at sign-in for the current user. |
| `Resources/` and `Helpers/` | Supply two palettes, control styles, vector icons, localized strings, and formatting. |

## From clipboard to document

1. A command in the window, the system tray, or the global shortcut opens `CreateWindow`. TempDesk reads the clipboard when the dialog opens or the user requests a refresh. It does not subscribe to clipboard changes.
2. `ClipboardService` runs on a separate STA thread. It attempts `OpenClipboard` up to six times. It reads native text buffers up to the first null terminator and calls `CloseClipboard` in a `finally` block. It freezes image data before passing it to another thread.
3. `ClipboardAnalyzer` prefers the first HTML table. HtmlAgilityPack parses the markup locally without loading external resources. The analyzer checks plain text for JSON and delimiters. `DelimitedText` handles escaped quotes, empty fields, and embedded line breaks. `RtfText` reads a subset of formatting instructions and skips fields containing objects.
4. `CreateViewModel` keeps the snapshot until the dialog closes. Users can choose a compatible format, set the input and CSV output delimiters, and toggle JSON indentation. The preview uses a limited portion of the snapshot. Saving uses the full snapshot without reading the clipboard again.
5. `FileConversionService` passes the stream to a converter. ClosedXML creates XLSX workbooks without assigning formulas. Open XML SDK creates DOCX documents. WPF codecs encode PNG and JPEG images. Text formats use .NET APIs.
6. `FileStorageService` opens the file with `CreateNew`, records the file ID with an incomplete flag, and marks the file ready after a successful write. If writing fails, only a verified incomplete file may be removed.

TempDesk reads and writes large files and builds workbooks off the UI thread. The main window uses `Busy` to serialize commands that modify state and cleanup retries triggered by the timer. The storage service assumes one writer. WPF drag-and-drop operations run on the window's dispatcher thread.

## Data and ownership

```text
%LOCALAPPDATA%\TempDesk\
  settings.json
  records\
    <id>.json
    <id>.lock
<selected parent folder>\TempDesk\
  sessions\
    session_YYYYMMDD_<id>\
  pinned\
```

By default, both trees share the same root. Selecting a different parent changes where new files are stored. Journals and settings stay in the user's profile, so TempDesk can find existing files and pins after a path change. Journals contain paths, names, IDs, deadlines, and operation states. They contain no clipboard or file contents.

`SingleInstance` uses a local named mutex and an activation event scoped to the user's SID. An exclusive handle to a `.lock` file with `DeleteOnClose` protects each session. A process cannot claim a session while another process holds the lock. Changing the storage root during a run also starts a new session.

### Rules for modifying files

- `FileNames` accepts a file name only. It checks reserved device names, invisible text direction controls, forbidden characters, length, and the parent directory. If a name is taken, it finds an available suffix.
- `LocalPaths` accepts local paths, checks every component from the volume root down, and rejects reparse points. `DirectoryGuard` holds parent directories open to prevent renames during critical operations.
- `LocalFile` verifies the open object's actual path, volume, 128-bit file ID, creation time, type, and hard link count. It opens handles for modifications with `FILE_FLAG_OPEN_REPARSE_POINT`. Renames and deletions use the verified handle.
- Before a rename or pin, the journal records the intended change. Recovery accepts a path only if its ID matches. Pinning moves the file into `pinned` under the same root. Unpinning makes it eligible for cleanup in the current run.
- JSON updates go through a temporary file in the same directory and are flushed to disk. The active journal is verified before it is rewritten or deleted. The trust model assumes control of the local user profile. The journals cannot protect against an attacker running as the same user.

### Cleanup

Journal entries determine the cleanup plan. TempDesk never scans the selected parent folder for files to delete. It persists the queue before acting. Pinned files, moves in progress, lost access permissions, and identity mismatches prevent deletion. An active transfer delay postpones the attempt. TempDesk removes a known empty session directory nonrecursively only after its ID matches.

When startup checks are enabled, TempDesk recovers sessions marked for cleanup and unfinished operations after a crash. Files deliberately kept by the user remain available until explicit cleanup. TempDesk skips damaged or locked journals. If an editor saves by replacing a file, the original journal entry can no longer authorize automatic deletion of the replacement.

For an outgoing drag, `FileTransfer` supplies absolute paths in `CF_HDROP` and allows only the copy operation. TempDesk records the retention deadline before the transfer and updates it when `DoDragDrop` returns. The app cannot detect when an upload finishes. No background service runs after exit.

## Extending TempDesk

To add a format, add an `OutputFormat` value, define compatibility in `ClipboardContent`, implement a stream converter, add a format choice and preview, and test that the output can be read back.

To add an English interface, create `Resources/Localization/Strings.en.resx` with the same keys, implement English plural selection, and move the remaining hard-coded Russian diagnostic strings out of the services.

Theme changes replace the first palette in `App.xaml`. After that replacement, `ThemeService` recolors the accent brushes when the selected accent is not the default blue. Keep color references in UI controls dynamic.
