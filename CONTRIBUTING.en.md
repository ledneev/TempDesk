# Contributing to TempDesk

[Русский](CONTRIBUTING.md) · **English**

TempDesk is a C# and WPF application for Windows 10 and 11 on x64. The project is licensed under the [MIT License](LICENSE).

## Set up your environment

Install Git and the [.NET 10 SDK for Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0) with WPF build tools. In Visual Studio, select the **.NET desktop development** workload. You can also work from PowerShell. The repository specifies the SDK version in `global.json`. The runtime alone cannot compile the project.

```powershell
git clone https://github.com/ledneev/TempDesk.git
Set-Location TempDesk
git switch -c feature/short-description
dotnet restore TempDesk.sln --locked-mode
dotnet build TempDesk.sln -c Debug --no-restore
dotnet run --project TempDesk\TempDesk.csproj --no-build
```

To debug in an IDE, open `TempDesk.sln`, set `TempDesk` as the startup project, and start debugging. If the app is already running, exit from the system tray menu first. A second launch activates the existing window.

## Make changes

- Follow `.editorconfig`. Keep each commit focused on one task. Describe its purpose in the commit message, for example `fix: retain pending records when a file is locked`.
- Keep both documentation languages in sync. Each English file sits next to its Russian counterpart with an added `.en` suffix, as in `README.md` and `README.en.md`.
- NuGet restore installs dependencies. After an intentional change to `PackageReference`, run `dotnet restore TempDesk.sln --force-evaluate` and check both `packages.lock.json` files. Update the notices in `docs/third-party`.
- For UI changes, use the existing styles, dynamic brushes, and Russian resource keys. Check the minimum window size, light and dark themes, display scaling, and keyboard navigation.
- For storage changes, start with a regression test in a dedicated temporary directory. Use synthetic files. Follow the [safe cleanup rules](ARCHITECTURE.en.md).
- Keep personal paths, real clipboard data, logs, signing keys, developer settings, and build outputs out of commits.

## Checks before a pull request

```powershell
dotnet restore TempDesk.sln --locked-mode
dotnet build TempDesk.sln -c Release --no-restore -warnaserror
dotnet test TempDesk.sln -c Release --no-build
dotnet list TempDesk.sln package --vulnerable --include-transitive
git diff --check
```

To run a subset of tests, use `dotnet test --filter FullyQualifiedName~ExcelTests`. Local runs skip the test that writes to the system clipboard. Never change GitHub Actions environment variables to force it to run. The real clipboard test belongs on a disposable Windows runner. Inject a snapshot for other scenarios.

Include a short description, risks, automated test results, and results from the [manual checklist](docs/MANUAL-TESTING.en.md) in the pull request. For UI changes, include screenshots with anonymized examples. Windows CI runs on pushes and pull requests to `main`. Never force-push to a shared branch.

## Publish a release

1. Update `Version` in `TempDesk/TempDesk.csproj`, the version in `TempDesk/app.manifest`, the changelogs, links, and both quick start guides (`PORTABLE.txt` and `PORTABLE.en.txt`). Check CI for the commit you plan to release.
2. Run `.\scripts\Publish-Portable.ps1` in PowerShell. For another build, use `-OutputDirectory` to select a new folder. Publishing leaves assembly trimming disabled.
3. Extract the ZIP to a fresh folder. Check that `TempDesk.exe` starts, files can be created, the exit warning appears, and the cleanup queue works. Verify the SHA-256 checksum.
4. Create a tag and release only for a verified commit and with the owner's permission. Attach the ZIP and checksum. Describe known limitations and the environments you actually tested.

See the [README](README.en.md) for build commands without packaging and instructions for running the portable version.
