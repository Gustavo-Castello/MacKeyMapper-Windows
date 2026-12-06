# Changelog

All notable changes to NerdKeys (called MacKeyMapper up to 2.3.1) are listed here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/).

## [3.0.0] - 2026-12-06

### Changed
- **MacKeyMapper is now NerdKeys.** New name for the app, the installer, the tray, the window and the GitHub
  repository (github.com/Gustavo-Castello/NerdKeys; the old address redirects). Nothing changes in how it works.
- **Automatic move from MacKeyMapper.** Updating from MacKeyMapper 2.1.0 or later through the tray installs NerdKeys
  and removes the old install (folder in Program Files, Start menu shortcut, scheduled task and the entry in
  Installed apps). Your mappings and settings are copied from `%APPDATA%\MacKeyMapper` to `%APPDATA%\NerdKeys`
  (the old folder stays as a backup), and **Start with Windows** keeps working with the new app.
- The program is now `NerdKeys.exe`, installed in `C:\Program Files\NerdKeys`. The error log is `NerdKeys.log`.
- Each release also carries `MacKeyMapper-Setup.zip` (same content as `NerdKeys-Setup.zip`) so older versions
  find the update.

### Tests
- Automated checks for the move: settings and backups are copied, existing NerdKeys settings are never overwritten,
  the old folder is kept, and **Start with Windows** moves from the old entry to the new one.

## [2.3.1] - 2026-12-06

### Changed
- **No more scroll bars in the main window.** It opens taller and a little wider (1120 × 880), so Quick settings
  fit without a scroll bar and the mappings table has no horizontal scroll bar, in English, Português and Español.
  On smaller screens the window is limited to the free area of the screen (above the taskbar); there the Quick
  settings panel still scrolls when needed.

## [2.3.0] - 2026-12-06

### Added
- **Dark mode.** MacKeyMapper follows the light or dark mode of Windows, including the title bars, lists,
  text boxes and the tray menu, and switches as soon as Windows does. A new **Appearance** setting
  (Automatic, Light, Dark) in the main window lets you force one.

### Changed
- **Quick settings are easier to read.** Language and Appearance show their title and description on top and
  a full-width list below, instead of squeezing the title and text next to the list. The panel scrolls when the
  window is short, so the last button is never cut off.
- **The mappings table no longer cuts off words.** The Enabled, fn and Suppress columns fit their text in English,
  Português and Español, and the window opens a little larger (1100 × 760).
- Check boxes, drop-down lists, text boxes, scroll bars and tooltips follow the app's style in both themes.

### Tests
- Automated checks that the light and dark palettes define the same colors, that text stays readable
  (WCAG contrast of at least 7:1 for main text and 4.5:1 for secondary text, links and buttons), and that every
  theme color is used dynamically in `App.xaml`.

## [2.2.0] - 2026-12-06

A reliability release. Nothing changes in how your keys work; MacKeyMapper just gets harder to break.

### Added
- **Only one copy runs at a time.** Opening MacKeyMapper again (Start menu, desktop shortcut, or while it
  already started with Windows) now brings up the settings window of the copy that is running. Before, a
  second copy installed a second keyboard hook and every mapped key fired twice (volume jumping two steps,
  two emoji panels).
- **Error log.** Unexpected errors are written to `MacKeyMapper.log` in the settings folder
  (tray menu → **Open settings folder**) and the app keeps running. The log stays on your PC; nothing is sent.
- **Report a problem…** in the tray menu opens the GitHub issue form, which asks for the details needed to help.
- Bug report and feature request forms on GitHub.
- Automated build on GitHub Actions for every change: build, more than 130 automated checks, a syntax check of every
  installer script, and the installer package.
- Releases are now built by GitHub Actions from the tagged source code, so the published
  `MacKeyMapper-Setup.zip` always matches what is in the repository.

### Changed
- **Settings are saved safely.** The settings file is written to a temporary file first and then swapped in,
  so a crash or power cut while saving can no longer leave a half-written file.
- **A damaged settings file is kept, not thrown away.** If `appsettings.json` cannot be read, MacKeyMapper
  saves a copy as `appsettings.corrupt-<date>.json`, starts with the defaults, and tells you where the copy is.
  Before, the defaults silently replaced your mappings on the next save.
- **Updates are always verified.** An update is offered only when GitHub publishes the SHA-256 of the package,
  and the download is always checked against it. Leftover downloads from earlier updates are cleaned up.

- **The battery icon follows the cable in about 2 seconds** instead of up to 10. With charge-only cable mode the
  charging state comes from the keyboard's Bluetooth battery report, which changes within 3 seconds of plugging
  or unplugging the cable (measured); MacKeyMapper now reads it every 2 seconds, reusing the keyboard's device
  path so each read costs one small Bluetooth request. The icon is only redrawn when something changes.

### Fixed
- The settings window's timers kept reading the battery after the window was closed.
- Battery reading is now covered by automated checks of the Bluetooth battery report, which is the only source of
  the percentage and the charging state while charge-only cable mode is on.
- A compiler warning in the brightness indicator (no visible change).

## [2.1.0] - 2026-12-05

### Added
- **fn keeps working while the keyboard charges.** "Charge-only cable" mode, on by default: the USB-C cable
  only charges and the keyboard stays on Bluetooth, where the fn fix works.
- Charging is detected over Bluetooth; the tray battery icon shows a bolt and refreshes every 10 seconds.
- In-app updates from GitHub Releases, with SHA-256 verification and one administrator prompt.
- Windowless `Setup.exe` with a small progress window, and an entry in **Settings → Apps → Installed apps**
  for uninstalling.
- Interface, installer and dialogs in English, Português (Brasil) and Español, following the Windows language.
- On-screen brightness indicator in the Windows 11 style when F1/F2 change the monitor brightness.
- A read-only HID report recorder (`tools/hid-probe/read-hid-reports.ps1`) for diagnosing keys.
- "Powered by NerdWork" in the app window and tray menu.

The `MacKeyMapper-Setup.zip` of 2.1.0 was refreshed on 2026-12-05 with the installer, update and language
features above. If you installed the first 2.1.0 package (with `Setup.cmd`), install 2.2.0 from the Releases page.

## [2.0.0] - 2026-12-05

### Added
- First public release, in no-driver mode: fn and the lock button are reported as F24 and F23 by rewriting the
  keyboard's cached Bluetooth HID descriptor. No kernel driver, no Test Mode, Secure Boot stays on.
- Mac top row (brightness, media, volume), fn + F1…F12 as plain function keys, fn + Delete as forward delete,
  fn/Globe alone for the emoji panel, the lock button to lock the PC.
- Optional Mac-style ⌘ shortcuts and full Mac mode.
- Keyboard battery in the system tray.
- Automatic detection of new or re-paired Apple keyboards.

[3.0.0]: https://github.com/Gustavo-Castello/NerdKeys/compare/v2.3.1...v3.0.0
[2.3.1]: https://github.com/Gustavo-Castello/NerdKeys/compare/v2.3.0...v2.3.1
[2.3.0]: https://github.com/Gustavo-Castello/NerdKeys/compare/v2.2.0...v2.3.0
[2.2.0]: https://github.com/Gustavo-Castello/NerdKeys/compare/v2.1.0...v2.2.0
[2.1.0]: https://github.com/Gustavo-Castello/NerdKeys/compare/v2.0.0...v2.1.0
[2.0.0]: https://github.com/Gustavo-Castello/NerdKeys/releases/tag/v2.0.0
