# Manual testing for TempDesk

[Русский](MANUAL-TESTING.md) · **English**

For each run, record the date, Windows version, display scale, TempDesk version, versions of the receiving apps, results, and observations. Use a dedicated local NTFS folder and synthetic data. Never send test documents to other people. For cloud services, use your own test environment with no sensitive information. Attaching a file to a draft can start an upload.

An unchecked box marks a test to perform. It makes no claim about compatibility.

## Setup

- [ ] Extract the entire ZIP into an empty folder. Verify the SHA-256 checksum. If available, use a separate Windows x64 machine without .NET installed to check that the app starts.
- [ ] Start a second instance. Confirm that the existing window comes to the front and no new session is created.
- [ ] In **Настройки** (Settings), choose a test parent folder. A `TempDesk` folder should appear inside it, containing `sessions` and `pinned`.
- [ ] Place a file named `не удалять.txt` (do not delete) in the parent folder and record its checksum. Create a separate original named `исходник.txt` (source) for import.
- [ ] Enable the exit warning and checks of previous sessions. Set the post-transfer delay to 120 seconds.

## Main spreadsheet scenario

Set the first column to text in Excel, Google Sheets, or Calc to preserve leading zeros. Paste the following tab-separated sample into the sheet, then copy the entire rectangular range. Keep the actual tabs between fields. For the formula test, use a plain text editor and the string `=1+2`.

```text
Код	Название	Количество	Цена	Примечание
00123	Блокнот	8	12,50	Казань
00456	Маркер		19.95	東京
00999	Книга	2	0	Ω
```

Repeat the steps for Excel, Google Sheets, LibreOffice Calc, an HTML table in a browser, and plain text from an editor. The columns are code, name, quantity, price, and notes.

- [ ] Press Ctrl+Shift+V outside TempDesk or click **Из буфера** (From clipboard) in its main window. Expect a file name, XLSX as the format, four rows, five columns labeled A–E, and row numbers.
- [ ] Check the leading zeros in A2, the empty C3 cell, and the characters in E3 and E4. Copy something else. The snapshot should stay the same until you click **Обновить** (Refresh).
- [ ] Click **Вставить и создать** (Paste and create). Double-click the XLSX file. Check values and cell types in the installed version of Excel and separately in Calc. Neither app should prompt you to repair the workbook.
- [ ] Test HTML with `rowspan`, `colspan`, bold text, a background color, and `br`. Compare the output with the markup available on the clipboard.
- [ ] Copy more than 80 rows and more than 60 columns. Check for a message that the preview is limited. Confirm that the bottom-right cell is present in the saved file.
- [ ] From a plain text editor, copy `=1+2`, `+1+2`, `@test`, `000912`, and `1234567890123456` separated by tabs. Open the XLSX file and confirm that the values remain strings. Check the CSV separately for the protective leading apostrophe.

## Drag and drop in both directions

For each receiving app, drag one file, then two selected rows. Check names, extensions, sizes, whether the attachments open, and whether the temporary source files remain intact. Drag the rows themselves. Test the copy path command separately.

| Destination | Steps | Expected result |
| --- | --- | --- |
| Windows File Explorer | Open a separate empty folder. Drag an XLSX and a TXT file into it. Compare the SHA-256 hashes of the originals and copies. | The copies match and the original rows remain in TempDesk. |
| Telegram Desktop | Open Saved Messages in a test account. Drag the documents into the chat, check the list before sending, then cancel. | The attachment preview shows the file names. |
| Browser | Create `drop.html` in a local folder using the example below. Open it in Edge, Chrome, or Firefox and drag rows onto the file input. | The field accepts one or more actual files. Data stays on the computer. |
| Webmail | Open a draft with no recipients in a test account. Drag the documents into the attachment area. Remove them after the check. | The attachments and their sizes appear. There are no text paths in the message body. |
| Outlook | Create a blank draft with no recipients. Drag the files into the attachment area. Check that they are attached as copies, then close the draft without sending. | Both files appear. An opened copy contains the expected data. |
| Discord | Use an isolated test space you control. Drag a file into the message field and cancel the attachment. | A file card appears. |

```html
<!doctype html>
<meta charset="utf-8">
<title>Local TempDesk test</title>
<input type="file" multiple style="padding:80px;border:2px dashed #245de0">
```

- [ ] Drag two files from File Explorer **into TempDesk**. A clear copy target should appear as you hover. Verify that both originals are still in place and their checksums are unchanged.
- [ ] Import the same files again. Expect ` (2)` before each extension. Dragging a row back onto TempDesk's own window should never create a duplicate.
- [ ] Drag a file into a receiving app and immediately exit TempDesk. The file should stay in place until the delay expires. After the delay, start TempDesk with checks of previous sessions enabled and confirm cleanup. For a long upload, wait for it to finish first.
- [ ] Select two rows, press Ctrl+C, and paste them into a separate test folder in File Explorer. Then use **Копировать путь** (Copy path) and paste into a text editor.

## Formats, commands, and interface

- [ ] Press Ctrl+N to create empty TXT, XLSX, CSV, DOCX, MD, JSON, and custom-extension files. Open the results. The JSON file should contain `{}`.
- [ ] Paste plain text and Markdown with Ctrl+V. Compare Unicode characters, spaces, blank lines, and line breaks.
- [ ] Test CSV with comma, semicolon, and tab delimiters, a quote inside a cell, and a line break inside a quoted field. Choose different input and output delimiters.
- [ ] Export formatted text to DOCX. Check paragraphs, bold, italics, and underlining. Paste a transparent PNG, save it as PNG and JPG, and check the dimensions and the white background in the JPG.
- [ ] Test JSON with and without indentation. For invalid JSON, the option should be unavailable with an explanation. Confirm that incompatible image and text formats are disabled.
- [ ] Check F2, F5, Enter, Delete, Ctrl+A, Ctrl+N, and Ctrl+V. While editing a name, Ctrl+A, Ctrl+C, Ctrl+V, and Delete should operate on the text.
- [ ] Check the right-click menu, the **…** button, opening the file location, and **Сохранить как…** (Save as). An existing external file must remain intact.
- [ ] Change the theme and accent color, cancel the settings dialog, and confirm the previous palette returns. Repeat and save the change, including a custom `#RRGGBB` value and the Windows accent. Test the minimum window size, maximized view, and display scaling at 100%, 125%, 150%, and 200%.
- [ ] Change the global shortcut. Test a shortcut already in use, disabling it with Backspace, and persistence across restarts. TempDesk must leave Ctrl+C and Ctrl+V alone outside the app.
- [ ] Test the tray menu, restoring the window from the tray, minimizing to the tray on close, starting minimized, and explicitly choosing **Выход** (Exit). Test launch at sign-in only in an isolated test profile. Restore the original setting afterward.

## Safety and recovery

- [ ] Try the invalid names `CON`, `LPT1.txt`, `..\outside`, and `name:stream`. The error should allow you to correct the name.
- [ ] Create a pinned document, an unpinned document, and an exported copy. Use File Explorer to copy an unrelated file directly into the current session folder. Only tracked, unpinned documents should disappear during cleanup. Verify the originals, pinned file, export, and unrelated file.
- [ ] After restarting, unpin a document and exit in automatic cleanup mode. The unpinned file should be eligible for cleanup.
- [ ] In confirmation mode, separately test canceling exit, exiting while keeping files, and exiting with cleanup. In manual mode, the list should survive a restart.
- [ ] Hold a test document open with deletion blocked and request cleanup. Check the warning, confirm the document is intact, and verify that cleanup retries after the lock is released or on the next launch.
- [ ] In an isolated test session, simulate an interruption of the TempDesk process only. On the next launch, check that the queue recovers, pins survive, and unrelated data stays untouched. Never terminate editor processes.
- [ ] In a separate test profile, test an unavailable storage root, a full disk, and damaged settings. Verify that the app preserves data and reports the error. Leave the user's working profile untouched.

## Results template

```text
Build and SHA-256
Operating system, display scale, file system
Source application and version
Receiving application and version
Steps and expected result
Actual result
Checks of the original, copy, pinned file, and cleanup retry
Limitations and issue link
```
