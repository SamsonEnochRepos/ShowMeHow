# Contributing to ShowMeHow

Thank you for helping. Please be kind and patient with everyone here.

## Before you start

- For a bug, [open an issue](https://github.com/SamsonEnochRepos/ShowMeHow/issues) with your Windows version, the app you were recording, what you did and what happened.
- For a large change, open an issue first so we can agree on it before you spend time.
- Never attach a guide, PDF or picture with private details. Live guides contain button and window names.

## Make a change

1. Fork the repository and create a branch.
2. Install the [.NET SDK](https://dotnet.microsoft.com/download) 10 or later, and NSIS (`winget install NSIS.NSIS`).
3. Make one focused change, in the style of the code around it.
4. Run `.\installer\build.ps1`. It builds the app, runs the file checks and makes the installer.
5. Run the tests below that match your change.
6. Add a line under `[Unreleased]` in [CHANGELOG.md](CHANGELOG.md), and update the README if people will notice the change.
7. Open a pull request saying what changed, why, and which tests you ran.

GitHub builds every pull request and runs the file checks. The other tests need a real screen, so they only run on your PC.

Contributions are accepted under the [MIT licence](LICENSE).

## Rules the app keeps

- It never clicks or types for the person following a guide.
- It has no network code.
- Ordinary typing is not recorded. The few exceptions are listed under [Privacy](README.md#privacy).
- If it is unsure which button is right, it shows no arrow.
- The program copied into a live guide is an exact copy, and works without installing anything.

## Where things are

| Files in `src` | What they do |
|---|---|
| `TrayApp.cs`, `Program.cs` | Start the app, the icon near the clock and the shortcut |
| `Recorder.cs`, `Shell.cs`, `Web.cs` | Record clicks, the Start menu, Search, the Run box and browsers |
| `Finder.cs`, `Player.cs` | Find a recorded button again and point the arrow at it |
| `ReviewWindow.*`, `PictureBoard.cs`, `StyleBar.*` | The guide window and its adjustable box |
| `SettingsWindow.*`, `Settings.cs`, `Theme.*` | Settings, and the light and dark look |
| `Mark.cs`, `Pictures.cs`, `PdfWriter.cs`, `Package.cs` | Draw boxes, cover areas, write the PDF and export the folder |
| `*Test.cs` | The tests below |

## Tests

Run these from `bin\Release\net48`. Add `| Out-Host` so PowerShell waits for the result.

- `.\ShowMeHow.exe selftest --files`: guides, exports, boxes, settings, covering and PDFs. Uses no mouse and opens no windows.
- `.\ShowMeHow.exe selftest --window <folder>`: saves pictures of the guide and settings windows, light and dark. They show your guides folder.
- `.\ShowMeHow.exe selftest --edit <folder>`: uses both windows with the real mouse and keyboard, with temporary settings. Leave the mouse and keyboard alone.
- `.\ShowMeHow.exe selftest`: real clicks in Windows Settings. Close Settings first and leave the mouse alone.
- `.\ShowMeHow.exe selftest --no-mouse`: only checks that buttons are found again.
- `.\ShowMeHow.exe selftest --start <folder>`: opens Calculator and About Windows from Start, Search and the Run box, and checks the steps. Needs English Windows with Calculator pinned to Start.
- `.\ShowMeHow.exe selftest --web <folder>`: records a search and some clicks on a small practice website, in Edge with a temporary profile. Needs a US keyboard layout. Leave the mouse and keyboard alone.
- `.\ShowMeHow.exe selftest --arrow <folder>`: saves pictures of the arrow. They can show your account name.
- `.\ShowMeHow.exe apptest <process> <window title text> <menu button, or -> <names|counts> <exe> [args]`:
  opens a new window of an app and checks its visible buttons.

## Results on one PC, 29 December 2026

Two guides were recorded with the shortcut, saved as zips by an earlier version, then followed with live arrows: one in Windows Settings, start to finish, and one in File Explorer to try the other step types and buttons.

| App | Buttons found correctly | Same buttons after restart | In a smaller window |
|---|---|---|---|
| File Explorer | 30/30 | 30/30 | 26/30 |
| Chrome (Wikipedia page) | 29/30 | 29/29 | 24/29 |

These check recognition only. The buttons that were missed got no arrow; none got a wrong one.
Word, VS Code and WhatsApp Web were tested with an earlier version only.

## Make a release

For maintainers:

1. Set `<Version>` in `ShowMeHow.csproj`, and move the `[Unreleased]` notes in the changelog under that version and date.
2. Commit, then push a matching tag, such as `v0.1.0`. The build stops if the tag and version differ.
3. GitHub builds the installer and checksums and makes a draft release. Check it, then press **Publish**.
