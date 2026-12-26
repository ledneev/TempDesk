# Working on TempDesk

[Русский](AGENTS.md) · **English**

Carry each task through to a verified result. Start by inspecting the current branch, working tree, and related services. Preserve the user's changes. When fixing a bug, reproduce it, address its cause, and add a regression test. Only report a successful build, launch, or compatibility check after observing the result.

## Stack and structure

- Windows 10 and 11 x64, C#, .NET 10, WPF, MVVM, and CommunityToolkit.Mvvm.
- ClosedXML for XLSX, Open XML SDK for DOCX, HtmlAgilityPack for local HTML parsing, and WPF codecs for images.
- `TempDesk.sln` contains the `TempDesk` application and the `TempDesk.Tests` xUnit project.
- `App.xaml.cs` manages the application lifecycle. `MainWindow.xaml` and `Views` define the UI. `ViewModels` contains commands and state. `Models` describes the data. `Services` handles Windows integration, conversion, settings, storage, and cleanup.
- Palettes and styles live in `Resources/Themes`, icons in `Resources/Icons`, and Russian strings in `Resources/Localization/Strings.resx`. Do not add Office editors, a server, clipboard history, telemetry, remote storage, or unnecessary dependencies.

## Required checks

Run these commands from the repository root on Windows with the .NET 10 SDK installed.

```powershell
dotnet restore TempDesk.sln --locked-mode
dotnet build TempDesk.sln -c Release --no-restore -warnaserror
dotnet test TempDesk.sln -c Release --no-build
dotnet run --project TempDesk\TempDesk.csproj -c Release --no-build
```

Use `.\scripts\Publish-Portable.ps1` for portable builds. For UI changes, check themes, minimum window size, and the user's workflow using the [manual test checklist](docs/MANUAL-TESTING.en.md). Report skipped checks separately. Never change the environment to make the disposable GitHub runner test write to the developer's clipboard.

## Architecture

- Use the existing models and services. Keep stream converters independent of the UI and file paths. Run expensive conversions and file operations off the dispatcher thread. Serialize storage operations.
- Use one snapshot for the preview and the saved file. Preview limits must never truncate the output.
- Read the clipboard only on request, on an STA thread, with a bounded number of attempts. Never deserialize arbitrary objects, open links, fetch external resources, or execute pasted content. Never write untrusted text as a formula. Test CSV, leading zeros, Unicode, empty cells, and multiline cells.
- Transfer real local paths through FileDrop with Copy semantics. Import by copying the original. Completing a drag-and-drop operation does not confirm that an upload has finished.

## File safety

1. Never delete unrelated user data, original imports, pinned documents, or files from another active session. Never clear the user-selected directory. Create work files in a unique session inside TempDesk's own subdirectory.
2. Take cleanup candidates from a verified journal while holding its lock. Neither a name pattern, an extension, nor a path alone proves ownership. Check the normalized path, direct parent, actual name obtained from the handle, and recorded file ID. Reject paths outside storage, reparse points, junctions, symbolic links, and hard links.
3. Never remove directories recursively in the app. Delete files only through verified handles. If verification fails, leave the data in place and tell the user. Never clear protective attributes or terminate another process to force deletion.
4. Persist the queue before deleting files. Respect the transfer delay and retry locked files. Minimizing to the tray must never start cleanup. Test manual mode, declining cleanup, and crash recovery.
5. Keep file tests inside directories created by the tests. Tests must leave the user's actual settings, startup configuration, documents, and clipboard unchanged.

## Handing off changes

Check `git status` and `git diff --check`. Split commits by purpose. Exclude secrets, personal data, and build artifacts. Preserve branch history. Changing the license or access permissions and creating a release require explicit instructions from the owner.
