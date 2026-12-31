<div align="center">

<img src="assets/ShowMeHow.png" width="120" alt="ShowMeHow icon">

# ShowMeHow

**Record a task in Windows once. Share it as a PDF, or as arrows on someone else's screen.**

[![Build](https://github.com/SamsonEnochRepos/ShowMeHow/actions/workflows/release.yml/badge.svg?branch=main)](https://github.com/SamsonEnochRepos/ShowMeHow/actions/workflows/release.yml)
[![Licence: MIT](https://img.shields.io/badge/licence-MIT-blue.svg)](LICENSE)
![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4.svg)
![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4.svg)
![Status: early version](https://img.shields.io/badge/status-early%20version-orange.svg)

[Features](#features) · [Demo](#demo) · [Install](#install) · [How to use it](#how-to-use-it) · [Privacy](#privacy) · [Releases](#releases) · [Contributing](#contributing)

</div>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/guide-dark.png">
  <img src="docs/images/guide-light.png" alt="The guide window: steps on the left, and the chosen step's picture with an adjustable orange box">
</picture>

ShowMeHow watches you do something once and turns it into a step-by-step guide. The person you send it to can follow the pictures, or let arrows on their own screen show them where to click. It never clicks for anyone: it points and waits.

> [!NOTE]
> This is an early version, tested on one PC. Following a live guide on someone else's PC is untested.

## Features

- **Records as you work.** Each click becomes a step with a picture and a sentence, such as `Click "Add"`.
- **Understands how apps are opened,** from the Start menu, Windows Search or the Run box.
- **Works in browsers.** Records searches, web addresses and clicks on pages, and names the website.
- **Adjustable box.** Move or resize it, and change its colour, thickness, shape and arrow.
- **Easy editing.** Reword, reorder and delete steps, add notes, and black out private areas.
- **PDF export.** One picture for each step, in a folder named after the guide.
- **Live guides.** Arrows point at the real buttons on the other person's screen. They install nothing.
- **Private.** No account and no network code. Guides stay on your PC until you share them.
- **Light and dark,** matching Windows.

## Demo

[**Watch the full video**](docs/videos/showmehow-demo.mp4) (1 min 12 s, no sound), or see each part below.

### Make a guide and share the PDF

Record the task once, check the steps, and export.

<img src="docs/videos/pdf-guide.gif" width="800" alt="Recording five clicks in Calculator, checking the steps, exporting, and scrolling through the finished PDF">

### Follow the live guide

The other person opens the exported program. Arrows show where to click, and they do the clicking.

<img src="docs/videos/live-guide.gif" width="800" alt="A live guide pointing an arrow at each Calculator button until every step is finished">

## Screenshots

| The PDF you share | Settings |
|---|---|
| <img src="docs/images/pdf.png" width="560" alt="Two pages of an exported PDF, with a boxed button in each picture"> | <picture>  <source media="(prefers-color-scheme: dark)" srcset="docs/images/settings-dark.png">  <img src="docs/images/settings-light.png" alt="The settings window" width="300"></picture> |

These are real ShowMeHow windows and a real export. The app inside the pictures, "Contoso Office Setup", is made up.

## Install

You need Windows 11, or Windows 10 with current updates.

1. Download `ShowMeHow-Setup.exe` from the [Releases page](https://github.com/SamsonEnochRepos/ShowMeHow/releases).
2. Run it. It does not ask for an administrator.
3. Leave "Desktop shortcut" and "Start with Windows" unticked unless you want them.

ShowMeHow then sits near the clock, as a dark window with an orange button. The installer is not signed yet, so Windows may warn about an unknown publisher.

**Uninstall:** right-click the icon near the clock and choose Exit, then remove ShowMeHow in Windows Settings > Apps > Installed apps. Your settings are removed, and saved guides are kept.

## How to use it

### Record a guide

1. Press `Ctrl+Alt+R`. A red "Recording" badge appears. It is left out of the pictures.
2. Do the task at a steady pace.
3. Press `Ctrl+Alt+R` again.
4. In the window that opens, give the guide a title and check every step:
   - Change the wording, drag steps into another order, or delete them.
   - Use **Add note** for typing, for example "Type your name". Typing is only recorded for searches and web addresses in a browser, and commands in the Run box.
   - Choose **Cover private area** and drag on a picture to black out anything private.

Opening an app counts as one step, however you do it:

- **Start menu:** only the app you clicked is boxed.
- **Windows Search:** the step names the result you opened, not the letters you typed.
- **Run box (`Windows key + R`):** the step includes the command, because nobody could follow it otherwise.

In a web browser (Edge, Chrome, Firefox, Brave, Opera, Vivaldi or Arc):

- **Address bar:** the step says what you typed, for example `Type "youtube.com" in the address bar, then press Enter`.
- **A website's search box:** the step names the website and the search, for example `On youtube.com, search for "cats", then press Enter`.
- **Clicks on a page:** the button or link is boxed, and the step names the website whenever it changes.

This window is the only chance to edit: a recording cannot be reopened after you close it.

### Change the box

The box starts where you clicked. With the **Box** tool:

- Drag it to move it, drag its handles to resize it, or drag on an empty area to draw a new one.
- Use the arrow keys to move it a little, or `Shift` with the arrow keys to resize it. Add `Ctrl` for bigger steps.
- Pick its colour, thickness and shape, and where the arrow comes from. **Apply to all steps** copies this look to every step, but not the position.
- **Reset box** puts it back where it was recorded, and `Ctrl+Z` undoes the last change.

This changes the pictures only. A live guide still points at the button you really clicked, in orange.

### Share it

Press **Export**. Everything goes in one folder named after the guide, inside `Documents\ShowMeHow` unless you chose another place in the settings:

```
How to add a printer\
  How to add a printer.pdf
  How to add a printer.exe    only with "Include live guide"
  steps.guide                 only with "Include live guide"
```

- **Pictures only:** send the PDF.
- **With live arrows too:** tick **Include live guide**, export, and send the whole folder. The program needs `steps.guide` beside it.
- **A download button in the PDF (optional):** export, upload the folder and share it with "Anyone with the link". Then press **Add a download link**, paste the link and export again.

Exporting again with the same title asks before replacing the old guide. Leaving **Include live guide** unticked then also removes the old program and `steps.guide`. Other files in the folder are not touched.

### Follow a live guide

Nothing gets installed.

1. If the guide arrived as a zip, right-click it and choose **Extract All**.
2. Open the program named after the guide and press **Start**.
3. Click what the arrow points at. Use **Skip**, **Back** or **Stop** if you get stuck.

Only do this if you trust the person who sent the guide.

### Settings

Click the ShowMeHow icon near the clock. While recording, clicking it stops the recording instead.

- **Start with Windows**
- **Where guides are saved.** Existing guides are not moved.
- **Recording shortcut**, normally `Ctrl+Alt+R`. Use two of Ctrl, Alt and Shift with a letter or number, or Ctrl or Alt with a function key.
- **Appearance:** match Windows, light or dark.
- **New guides:** how the box looks, and whether a live guide is included.

## If something goes wrong

| What you see | What to do |
|---|---|
| Another program already uses `Ctrl+Alt+R` | Click the ShowMeHow icon near the clock and choose another shortcut. |
| "Please extract the zip first" | Right-click the zip, choose **Extract All**, and open the copy in the new folder. |
| A live guide opens ShowMeHow itself, with no **Start** button | `steps.guide` is missing. Copy the whole folder again. |
| `app window not open` | Open the app the guide was recorded in. |
| `not on this screen` | Go to the right page, or make the window bigger. |
| `equally good matches` | Two buttons look identical, so no arrow is shown. Follow the PDF, then press **Skip**. |
| "No arrow for this one" | Windows could not name that spot. Follow the PDF, then press **Next**. |

## Known limits

- Typing, scrolling and dragging are not recorded, apart from searches, web addresses and opening apps with Search or the Run box.
- A website's search box is recognised by its name. One that does not call itself a search box is treated as ordinary typing.
- Browser keyboard shortcuts, such as `Ctrl+T`, are not recorded.
- Live arrows need the same browser the guide was recorded in, and cannot point at page content that has changed, such as a different list of videos.
- Windows does not let live arrows appear over the Start menu or Search. The small ShowMeHow window says what to click there, and still moves on by itself.
- Live arrows can fail if the other person's app version, Windows language or window size is different. The pictures still work.
- Apps run as administrator, and apps that do not name their buttons, will probably not work with live arrows.
- PDF pages are images, so their text cannot be selected or read by a screen reader.

## Privacy

- While recording, ShowMeHow notices the Windows key, `Windows key + S`, `Q` or `R`, and Enter. For other keys it notices only that something was pressed, not what.
- The only typed text it keeps is a command you start from the Run box, and what you type in a browser's address bar or a website's search box. If it is private, change the wording and cover it in the picture. Email addresses, and the part of a web address after `?` or `#`, are left out of the wording, but can still be seen in the picture.
- Password boxes, messages and other forms on websites are not read.
- While following a live guide, ShowMeHow notices Enter so it can move on after a search.
- Settings are kept in `%APPDATA%\ShowMeHow\settings.json` on your PC.
- ShowMeHow has no network code. You choose what to upload and send.
- Pictures show whatever was in the app's window, such as your name or email address. Check and cover them before sharing.
- Live guides contain button and window names but no pictures. Names containing an email address are removed. Other names stay, so check the steps.

## Build it yourself

You need the [.NET SDK](https://dotnet.microsoft.com/download) 10 or later, and NSIS (`winget install NSIS.NSIS`).

```powershell
.\installer\build.ps1
```

This builds the app, runs the file checks and makes `publish\ShowMeHow-Setup.exe`.

The app is C# on .NET Framework 4.8, which is part of Windows, so people who receive a guide need nothing extra. [CONTRIBUTING.md](CONTRIBUTING.md) describes the code, the tests and the test results.

## Releases

Releases are on the [Releases page](https://github.com/SamsonEnochRepos/ShowMeHow/releases). Each one has:

- `ShowMeHow-Setup.exe`, the installer
- `ShowMeHow.exe`, the program on its own
- `SHA256SUMS.txt`, to check your download

To check a download, compare this with the line in `SHA256SUMS.txt`:

```powershell
Get-FileHash .\ShowMeHow-Setup.exe
```

Changes are listed in the [changelog](CHANGELOG.md).

### Code signing policy

Releases are not signed yet. The project intends to apply to the [SignPath Foundation](https://signpath.org/), which signs open-source projects for free.

- **Author, reviewer and approver:** [SamsonEnochRepos](https://github.com/SamsonEnochRepos)
- Releases are built by [GitHub Actions](.github/workflows/release.yml) from this repository.
- Changes from anyone else are reviewed before they are merged, and every signed release will be approved by hand.
- This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

## Contributing

Bug reports, ideas and pull requests are welcome. Trying a live guide on a second PC is especially useful, because that has not been tested.

- **Report a bug or suggest something:** [open an issue](https://github.com/SamsonEnochRepos/ShowMeHow/issues). Say which Windows version and app you used. Cover private details in any pictures.
- **Change the code:** read [CONTRIBUTING.md](CONTRIBUTING.md) first.
- **Report a security problem:** do not post the details in a public issue. Follow [SECURITY.md](SECURITY.md).

## Licence

ShowMeHow is released under the [MIT licence](LICENSE). You can use, change and share it, including commercially, if you keep the copyright and licence notice.

### Other licences

| Project | Used for | Licence |
|---|---|---|
| [PolySharp](https://github.com/Sergio0694/PolySharp) | Newer C# features, compiled into the app | MIT |
| [NSIS](https://nsis.sourceforge.io/) | Makes the installer, and is part of it | zlib/libpng, with LZMA compression under the Common Public License 1.0 |
| [.NET Framework reference assemblies](https://github.com/microsoft/dotnet/tree/main/releases/reference-assemblies) | Building only, not shipped | Microsoft, see the project page |

The notices are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Windows, Edge, Chrome and other product names belong to their owners. ShowMeHow is not connected with them.
