# Changelog

[Русский](CHANGELOG.md) · **English**

## 0.1.1 — December 26, 2026

- In Settings → Appearance, choose one of eight presets, use the Windows accent, or enter a custom `#RRGGBB` color. Buttons, file icons, and artwork update immediately. Cancel restores the previous color. Thanks to [@pestov-dev for PR #1](https://github.com/ledneev/TempDesk/pull/1).
- TempDesk is now licensed under the [MIT License](LICENSE). Builds include `LICENSE.txt` alongside `TempDesk.exe`.
- Added [English documentation](README.en.md). The portable archive includes quick start guides in Russian and English.

## 0.1.0 — December 24, 2026

First release for Windows x64.

### Documents

- Create empty files or turn text, tables, formatted text, and images into TXT, MD, JSON, CSV, XLSX, DOCX, PNG, and JPG files.
- Preview spreadsheets with row numbers and column letters. Import HTML, CSV, and TSV while preserving leading zeros. Potential formulas are written as text.
- Copy files, drag them in and out of TempDesk, select multiple rows, save external copies, and pin files.

### Storage and Windows integration

- Each session has a unique folder and local file ownership records. TempDesk checks for file and folder replacement, delays cleanup after transfers, retries pending operations, and recovers after a crash.
- Russian interface with light, dark, and system themes. System tray, single-instance activation, a configurable global shortcut, and optional launch at sign-in.
- Windows CI, xUnit tests, documentation, and a portable build with the .NET 10 runtime.

### Limitations

HTML and RTF support is partial. TempDesk cannot track whether another app has finished transferring a file. See the [README](README.en.md) for all limitations and the environments tested.
