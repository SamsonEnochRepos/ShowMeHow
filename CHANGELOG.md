# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Added

- Demo video in the README, showing the PDF and the live guide.

## [0.1.0] - 2026-12-30

First release.

### Added

- README screenshots, contributing guide, security policy and third-party notices.
- The box in each picture can be moved, resized, redrawn and reset, and its colour, thickness, shape and arrow can be changed for one step or all of them.
- Settings page, opened by clicking the icon near the clock: start with Windows, where guides are saved, the recording shortcut, light or dark appearance, and defaults for new guides.
- Steps can be dragged into another order, moving as you drag to show where they will land, and `Ctrl+Z` undoes box changes as well as covered areas.
- `selftest --window` saves pictures of the windows, and `selftest --edit` uses them with a real mouse and keyboard.
- Searches in a browser are now recorded, with the website's name: in the address bar, and in a website's own search box.
- Steps name the website when it changes, and clicks on web pages box the link or button instead of the page around it. Stray spaces in names are removed from the wording, and very large list rows are not boxed.
- Live guides move on when Enter is pressed after a browser search.
- `selftest --web`: checks recording and following a search in Edge.
- `selftest --files` now also checks browser wording, website names and what is left out for privacy.
- Opening an app with Windows Search or the Run box (`Windows key + R`) is now recorded as a step, including when Enter is used instead of a click.
- Steps say when a panel was opened by keyboard, for example `Press the Windows key, then click "Settings"`.
- `selftest --start`: checks recording from the Start menu, Search and the Run box.
- Tray app: `Ctrl+Alt+R` starts and stops recording, with a badge while recording.
- Double-clicks, right-clicks and a picture of each step are now recorded. Typing still is not.
- Window to edit, reorder, delete and add steps, and to cover private parts of pictures.
- PDF export with a picture for each step and an optional button that downloads a live guide.
- Live guides: an exact copy of the app and a steps file, which need no installation.
- Back, Skip, Next and Stop buttons while following a guide.
- Installer and uninstaller for the current user, without administrator rights.
- `selftest --files`: checks guides, exports, boxes, settings, covering and PDFs without using the mouse.
- MIT licence, and a GitHub workflow that builds the installer and drafts releases.
- This changelog.
- `record`: saves clicked buttons to a guide file, without typed text or names containing an email address.
- `play`: points an arrow at each recorded button and moves on when the person clicks it.
- `selftest`: checks recording and replay in Windows Settings, with `--no-mouse` and `--arrow` options.
- `apptest`: checks whether an app's visible buttons can be found again, without using the mouse.
- README with usage, test results for five apps, known limits and privacy notes.

### Changed

- README reorganised, with features, releases and licences. The test instructions and results moved to `CONTRIBUTING.md`.
- New guide window with step cards, a larger picture, and light and dark modes.
- One Export button saves the PDF, and optionally the live guide, in a folder named after the title. Live guides are no longer zipped, and their program is named after the guide.
- Exporting over an older guide asks first, and changes nothing if one of its files is open in another program.
- The download link in the PDF is now an optional extra. The PDF first says how to open the live guide beside it.
- Clicking the icon near the clock opens the settings instead of starting a recording. It still stops one.
- Uninstalling also removes the settings file.
- New icon for the app, the installer, live guides and the README. It is drawn at the right size near the clock instead of being shrunk.
- The installer tells Windows to redraw icons, so an update does not keep showing the old one.
- `selftest --files` now also checks that the icon has its own small and large sizes.
- The keyboard watcher now also notices that some other key was pressed, but not which one, to tell typed searches from text a page fills in itself.
- README now covers browser recording, its limits and its privacy.
- Windows' own readers are used for older windows instead of .NET's, which hid web content inside other apps, such as Search results.
- The app now uses .NET Framework 4.8, which is part of Windows, instead of .NET 10.
- README now covers installing, recording, sharing and following a guide, plus privacy, building, the code signing policy and new test results for File Explorer and Chrome.
- Button details are read in one request, which makes searching faster in Chrome.

### Fixed

- A click on something without a name could box the whole window. Only the clicked spot is boxed now.
- Clicking an app in the Start menu boxed part of the window behind it. Only the app is boxed now, and the picture is cropped to the menu.
- A click on something that closes at once could be recorded as whatever was behind it.
- Files and folders in File Explorer were recorded as "Name", and could be matched by row number instead of by name.
- Searching for a button could crash if a window closed or was busy at that moment.
- Buttons in custom title bars could not be recorded.
- Recording crashed on items that report no control type.
- The arrow could be hidden behind other always-on-top windows.
- The arrow could point at a button outside the visible part of a window.
- README ended with stray UTF-16 text, which made tools treat the file as binary.

### Removed

- Research notes are no longer part of the repository.
