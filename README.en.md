# TempDesk

[Русский](README.md) · **English**

[![Windows CI](https://github.com/ledneev/TempDesk/actions/workflows/ci.yml/badge.svg)](https://github.com/ledneev/TempDesk/actions/workflows/ci.yml)
[Version 0.1.1 for Windows x64](https://github.com/ledneev/TempDesk/releases/tag/v0.1.1) · [Manual testing](docs/MANUAL-TESTING.en.md) · [Architecture](ARCHITECTURE.en.md)

TempDesk turns clipboard contents into files you can share. Copy a range of cells, press **Ctrl+Shift+V**, check the columns, then click **Вставить и создать** (Paste and create). Drag the resulting XLSX file from the list into an app that accepts files.

TempDesk runs locally. You can create documents without Office, an internet connection, an account, or a server. The app keeps no clipboard history and sends no telemetry.

The interface is in Russian. This guide pairs the labels you see on screen with their English meanings.

![TempDesk showing one pinned spreadsheet and four temporary files](docs/screenshots/list.png)

## Run without installing

1. Download the [ZIP for Windows x64](https://github.com/ledneev/TempDesk/releases/download/v0.1.1/TempDesk-0.1.1-win-x64-portable.zip).
2. Open the [SHA-256 checksum file](https://github.com/ledneev/TempDesk/releases/download/v0.1.1/TempDesk-0.1.1-win-x64-portable.zip.sha256) and compare the checksum with the `Hash` value from PowerShell.

   ```powershell
   Get-FileHash .\TempDesk-0.1.1-win-x64-portable.zip -Algorithm SHA256
   ```

3. Extract the **entire** archive to a local drive. Keep the libraries alongside `TempDesk.exe`.
4. Open `TempDesk.exe`. The package includes .NET 10 and WPF. You only need the SDK to build from source.

The build is unsigned. TempDesk targets Windows 10 and 11 on x64. Local testing used Windows 11 Pro x64.

> **By default, TempDesk warns you on exit and permanently deletes unpinned files from the current session, bypassing the Recycle Bin.** To keep a document, click the pin icon or choose **Сохранить как…** (Save as). Wait for uploads to finish before exiting.

## Work with files

| Task | How to do it |
| --- | --- |
| Create an empty file | Click **Создать файл** (Create file) or press Ctrl+N. Enter a name and choose a format. |
| Create a file from the clipboard | Click **Из буфера** (From clipboard) or press Ctrl+V in the main window. The default global shortcut is Ctrl+Shift+V. |
| Refresh the preview | Copy new data and click **Обновить** (Refresh). TempDesk saves the snapshot shown in the dialog. |
| Import existing files | Drag them into the window. TempDesk copies the originals and adds ` (2)`, ` (3)`, and so on to duplicate names. |
| Transfer one or more files | Use Ctrl or Shift to select rows, then drag them to another app or press Ctrl+C. |
| Open a file | Double-click it or press Enter to launch the default Windows app. TempDesk asks for confirmation for unknown file types. |
| Manage files | Right-click a row or click **…** to rename a file, copy its path, pin it, save a copy, or show it in File Explorer. |
| Open the current session folder | Click the path below the toolbar. |
| Clean up | Click **Очистить** (Clean up) and confirm to remove tracked, unpinned files, including those kept from earlier sessions. |

In the main window, **Ctrl+A** selects all rows, **F2** renames a file, **Delete** removes the selection, and **F5** refreshes the list. Standard text editing shortcuts work in input fields.

## File formats

![Spreadsheet preview showing product codes, prices, and columns A–E](docs/screenshots/paste.png)

| Format | Output |
| --- | --- |
| XLSX | A ClosedXML workbook with a worksheet named `Лист1`. TempDesk prefers an HTML table, then TSV or CSV. You can choose the input delimiter manually. |
| TXT, MD | The original text in UTF-8, preserving line breaks. |
| CSV | UTF-8 with a BOM. Supports quoted fields and embedded line breaks. Choose the output delimiter independently. A leading apostrophe protects against potential formulas. |
| DOCX | An Open XML document with paragraphs and tabs. Where possible, TempDesk preserves bold, italic, underlining, and text color from HTML or RTF. |
| PNG, JPG | An image with a preview. JPEG output uses quality 92 and a white background for transparent areas. |
| JSON | Validated JSON with optional indentation. A new empty document contains `{}`. |
| Other extensions | Available only for empty files. Built-in formats use their respective converters. |

In XLSX files, TempDesk writes potential formulas as text. It preserves leading zeros in identifiers, long numbers, ambiguous dates, and thousands separators. HTML import supports some merged cells, colors, borders, alignment, and font styles. TempDesk cannot recover underlying values, formulas, or formatting missing from the clipboard.

The preview shows up to 80 rows and 60 columns, or 6,000 characters of text. The saved file uses the full snapshot. The converter reports an error if the data exceeds the dimensions of one Excel worksheet or 32,767 characters in a cell.

[CSV example](docs/screenshots/csv.png) · [Empty folder](docs/screenshots/empty.png) · [Dark theme](docs/screenshots/dark.png) · [Cleanup settings](docs/screenshots/settings1.png)

## Storage and cleanup

By default, TempDesk uses `%LOCALAPPDATA%\TempDesk`. Each launch creates a folder named `sessions\session_YYYYMMDD_GUID`. Pinned files live in `pinned`, settings in `settings.json`, and file ownership records in `records`. If you choose a different parent folder, TempDesk creates its own `TempDesk` folder inside it. The settings and records stay in LocalAppData. The new path applies to new files. Existing files stay where they are.

| Cleanup mode | What happens when you exit |
| --- | --- |
| При выходе (On exit) | TempDesk cleans up the current session. A warning is enabled by default. |
| С подтверждением (Ask first) | Choose to clean up, keep the files for manual cleanup, or cancel the exit. |
| Только вручную (Manual only) | Files remain available after a restart. You decide when to remove them. |

- Unpin a file before deleting it. Cleanup excludes copies saved outside TempDesk and the originals of imported files.
- After you drag a file out or copy it to the clipboard, TempDesk allows 120 seconds for the transfer by default. You can set this delay from 0 to 86,400 seconds. Dropping a file does not confirm that an upload has finished.
- Locked files and files still within the transfer delay stay on disk. TempDesk checks the cleanup queue every 30 seconds while running. The timer stops on exit. On the next launch, the queue resumes if checking previous sessions is enabled and cleanup is set to an automatic or confirmation mode.
- You can set the window to minimize to the system tray on close. This leaves your files in place. To quit, choose **Выход** (Exit) from the tray menu. Starting TempDesk again brings the existing window to the front.
- Choose the system, light, or dark theme and an accent color. You can start minimized, change or disable the global shortcut, and launch TempDesk at Windows sign-in. Launch at sign-in is off by default.
- If the settings file is damaged, TempDesk switches to confirmation mode and disables automatic checks of previous sessions. Review and save the settings again.

## Build from source

Install Git and the [.NET 10 SDK for Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0). In Visual Studio, select the **.NET desktop development** workload. You can also use Rider with .NET 10 support. The first restore needs access to NuGet or a populated local cache. Restore installs the dependencies for you.

```powershell
git clone https://github.com/ledneev/TempDesk.git
Set-Location TempDesk
dotnet --list-sdks
dotnet restore TempDesk.sln --locked-mode
dotnet run --project TempDesk\TempDesk.csproj
```

To build and test in Release mode, run these commands from the repository root.

```powershell
dotnet build TempDesk.sln -c Release --no-restore -warnaserror
dotnet test TempDesk.sln -c Release --no-build
```

Local runs skip one integration test to protect your clipboard. That test runs on disposable Windows runners in GitHub Actions.

To publish a self-contained build without a ZIP archive, run the following command.

```powershell
dotnet publish TempDesk\TempDesk.csproj -c Release -r win-x64 --self-contained true --no-restore -p:PublishTrimmed=false -p:DebugType=None -o .\artifacts\publish
```

To create a portable package, run the script below from the repository root. It restores locked dependencies, builds in Release mode, and runs the tests. It writes the output folder, ZIP archive, and SHA-256 checksum to `artifacts`. The package includes [Russian](docs/PORTABLE.txt) and [English](docs/PORTABLE.en.txt) quick start guides, the license, and third-party notices.

```powershell
.\scripts\Publish-Portable.ps1
```

For another build, choose a fresh destination with `-OutputDirectory .\artifacts\second-build`. The script never overwrites an existing archive or creates a GitHub release.

## Known limitations

- Storage requires regular local directories on a file system that supports Windows file IDs. Testing used NTFS. Network paths, reparse points, hard links, and importing entire directories are unsupported.
- If an editor replaces a file with a new one under the same name, the ownership check prevents deletion. Open the folder, save the version you need, and review the remaining file manually. TempDesk does not automatically track files placed directly in its folder through File Explorer.
- HTML import focuses on the first table and basic styles. Complex formatting, charts, formulas, and full RTF support are outside its scope. Check the preview when a delimiter is ambiguous.
- Limits are 128 MiB per clipboard format, 64 million pixels per image, and 5 million cells per HTML table. Large workbooks are built in memory.
- Command-line checks with LibreOffice 26.8.4 on Windows verified that it could read generated XLSX and DOCX files. Windows tests cover `CF_HDROP`. File transfers to specific messengers, browsers, and email clients, as well as installed Excel and Windows 10, require [separate manual testing](docs/MANUAL-TESTING.en.md).

## For developers

[Contributing](CONTRIBUTING.en.md) · [Architecture](ARCHITECTURE.en.md) · [Roadmap](ROADMAP.en.md) · [Changelog](CHANGELOG.en.md) · [Instructions for coding assistants](AGENTS.en.md)

## License

TempDesk is licensed under the [MIT License](LICENSE). Builds from the current source include `LICENSE.txt` alongside `TempDesk.exe`.

[Third-party components](docs/third-party/README.en.md) retain their own licenses.
