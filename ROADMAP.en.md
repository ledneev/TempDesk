# TempDesk roadmap

[Русский](ROADMAP.md) · **English**

## Completed in 0.1.0

- [x] Russian desktop interface, empty folder view, Windows themes, in-app commands, and file menus.
- [x] Empty files and clipboard export to TXT, MD, JSON, CSV, XLSX, DOCX, PNG, and JPG.
- [x] Table previews, basic HTML styles, input and output delimiters, conservative number detection, and protection against formula execution.
- [x] FileDrop transfers in both directions, saving external copies, and pinning files.
- [x] Session locks, ownership checks, cleanup modes, transfer delays, and recovery after interruption.
- [x] System tray, activation of the existing window, a configurable global shortcut, and optional launch at sign-in.
- [x] Windows tests, CI, developer guides, and self-contained packaging for Windows x64.

## Next checks

- [ ] Run the [manual test checklist](docs/MANUAL-TESTING.en.md) on Windows 10 and 11 at different display scales with a range of editors and receiving apps. Record versions and results.
- [ ] Collect anonymized HTML regression samples from Excel, Calc, and Google Sheets, including line breaks and number formats from different locales.
- [ ] Measure startup time, memory use, and conversion time for large ranges. Add cancellation for long operations with safe cleanup of incomplete files.

## Possible improvements

- Provide clearer guidance when an external editor replaces a document. Give the user a way to explicitly import a fresh copy.
- Support more table styles, let users choose column types, and export ranges that span multiple pages.
- Localize the interface into English and test it with Windows Narrator.
- Sign builds if the owner has a certificate. Test ARM64 separately if needed.

The priorities are local operation, few steps per task, and data safety. Further work depends on feedback from the project owner.
