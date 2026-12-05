# MacKeyMapper

**Your Apple Magic Keyboard (with Touch ID) working on Windows the way it does on a Mac.**

[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4)](#requirements)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Version](https://img.shields.io/badge/version-2.1.0-orange)](../../releases)
[![Languages](https://img.shields.io/badge/languages-English%20%C2%B7%20Portugu%C3%AAs%20%C2%B7%20Espa%C3%B1ol-8A2BE2)](#languages)

MacKeyMapper is a free, lightweight tray app that fixes the keys Windows does not understand on an
Apple keyboard. No kernel driver, no Test Mode, no subscription, no account. It also works with
**Secure Boot on**.

![MacKeyMapper main window with the Mac top row mappings](docs/main-window.png)

<p align="center">
  <img src="docs/install-window.png" alt="The windowless installer's progress window" width="420">
</p>

> **Not affiliated with Apple.** "Apple" and "Magic Keyboard" are trademarks of Apple Inc.

---

## Why you'll like it

| On your Apple keyboard | With MacKeyMapper |
| --- | --- |
| **F1 … F12** keys | Brightness, media, volume and search, like on a Mac |
| **fn + F1 … F12** | Still send plain F1 … F12 (for IDEs, Postman, etc.) |
| **fn + Delete** | Forward delete |
| **Globe / fn** key alone | Opens the Windows emoji panel (`Win + .`) |
| **Lock button** (Touch ID) | Locks the PC |
| **⌘C / ⌘V / ⌘X / ⌘A / ⌘Z / ⌘S …** | Mac-style shortcuts (optional) |
| **⌘L / ⌘D / ⌘R / ⌘Tab / ⌘Space** | Full Mac mode (optional) |
| **⌘← / ⌘→**, **⌥ + arrows** | Line start/end and word navigation |
| **⌘⇧3 / ⌘⇧4** | Screenshots |
| **Battery** | Tray icon with the keyboard's charge, and a bolt while charging |
| **fn while charging** | "Charge-only cable" mode: the USB cable charges, the keyboard stays on Bluetooth and fn keeps working |

Everything can be remapped to other actions, apps, commands or keys from the settings window.

---

## Requirements

- Windows 10 or Windows 11 (64-bit)
- An Apple Magic Keyboard with Touch ID, connected over **Bluetooth** (tested on the 2024 model, product ID `0x0321`)
- Administrator rights **once**, during installation

## Install

1. Open the [**Releases**](../../releases) page and download **`MacKeyMapper-Setup.zip`**.
2. Extract the zip to any folder (right-click → **Extract All**).
3. Double-click **`Setup.exe`** and accept the Windows administrator prompt (UAC) once.
4. A small progress window shows each step. When it says **"Done!"**, click **Close**.
   MacKeyMapper opens and stays in the system tray.

That's it. No terminal, no commands, no console windows.

> **Windows SmartScreen:** `Setup.exe` is not code-signed yet, so Windows may show
> *"Windows protected your PC"* the first time. Click **More info → Run anyway**. The launcher's
> source is in [`setup/SetupLauncher.cs`](setup/SetupLauncher.cs); it only starts the PowerShell
> installer in [`installer/`](installer/).

If fn does not respond right after installing, restart the PC once.

## Quick start

| Action | How |
| --- | --- |
| Open settings | Double-click the tray icon, or right-click → **Open settings…** |
| Add a mapping | **+ Add** in the main window |
| Detect a key you don't know | **Detect key…**, then press it |
| Apply the Mac top row | **Mac top row** button (F1–F12 become brightness, media and volume) |
| Pause remapping | Tray menu → **Pause remapping** |
| Change language | Main window → **Language** (Automatic, Português, English, Español) |

## Features

- **Tray-first**: runs quietly in the system tray; start with Windows if you like.
- **Visual mapping editor**: each mapping has a source key, an action, an argument, and a rule for fn
  (*always*, *only without fn*, or *only with fn*).
- **Built-in actions**: lock, sleep, brightness, task view, search, notifications, emoji, screenshot,
  volume, media, keyboard shortcuts, launch an app, run a command, send a key.
- **Battery in the tray**: percentage over Bluetooth, with a bolt while the cable is charging.
- **Charge-only cable**: keeps fn working while the keyboard is charging over USB (toggle in the app or the tray).
- **Built-in updates**: checks GitHub Releases once a day, verifies the SHA-256 of the download, and
  installs with one click and one administrator prompt. Your settings are kept.
- **Clean install and uninstall**: a windowless `Setup.exe` with a progress window; uninstall from
  **Settings → Apps → Installed apps**.
- **Multilingual**: English, Português and Español, following your Windows language automatically.

## Charging over the USB cable

When the USB-C cable is connected, a Magic Keyboard normally switches from Bluetooth to a USB connection,
and Windows then hides the fn key from every app. MacKeyMapper enables **"Charge-only cable"** during
installation. It uses a standard Windows device-installation policy so Apple keyboards are not installed
as USB devices over the cable. The cable only charges, the keyboard stays on Bluetooth, and the tray
shows the charging bolt.

- If the cable was already connected when you turned the mode on, unplug it and plug it back in once.
- Bluetooth must be on to type while charging.
- To use the keyboard over the cable instead (without fn), turn the mode off in the app window or the tray
  menu. This asks for administrator rights. Uninstalling also turns it off.

## Updates

MacKeyMapper checks this repository's [Releases](../../releases) on startup and then once a day. When a
newer version exists, a tray notice appears. Click it (or **Update to version …** in the tray menu),
confirm, and accept the administrator prompt. The app downloads `MacKeyMapper-Setup.zip` from GitHub,
verifies its SHA-256, installs it and restarts. The check is an anonymous request to the public GitHub API
and sends no personal data. You can turn the notices off with **Notify about new versions** in the tray menu.

## Uninstall

Open **Settings → Apps → Installed apps**, find **MacKeyMapper** (publisher NerdWork), and click
**Uninstall**. The charge-only mode is turned off as well. Restart the PC afterwards to restore the
default fn behaviour.

## Languages

The interface is available in **English**, **Português (Brasil)** and **Español**. MacKeyMapper uses your
Windows display language automatically; you can force one in the main window under **Language**.
Other languages fall back to English. Adding a language means adding one dictionary to
[`MacKeyMapper.Core/Localization.cs`](MacKeyMapper.Core/Localization.cs).

## How it works

Apple keyboards send fn and the lock button through a vendor-specific HID usage that Windows ignores.
MacKeyMapper rewrites the cached Bluetooth HID report descriptor of your keyboard so those two keys are
reported as standard **F24** (fn) and **F23** (lock). Windows then delivers them as ordinary keys, and a
normal low-level keyboard hook reads them. No kernel driver is involved.

Key files:

- [`MacKeyMapper.Core/FnDescriptorPatch.cs`](MacKeyMapper.Core/FnDescriptorPatch.cs): detects whether the descriptor fix is applied
- [`MacKeyMapper.Core/AppleKeyboardWatcher.cs`](MacKeyMapper.Core/AppleKeyboardWatcher.cs): watches for new or re-paired Apple keyboards
- [`tools/hid-probe/patch-fn-lock.ps1`](tools/hid-probe/patch-fn-lock.ps1): applies or restores the descriptor fix
- [`MacKeyMapper.Core/CableChargeOnly.cs`](MacKeyMapper.Core/CableChargeOnly.cs) and [`installer/cable-charge-only.ps1`](installer/cable-charge-only.ps1): charge-only cable mode
- [`MacKeyMapper.Core/BatteryReader.cs`](MacKeyMapper.Core/BatteryReader.cs): battery level and charging state from the keyboard's HID power page
- [`installer/`](installer/): installer and uninstaller scripts

## Limitations

- The fn fix works over **Bluetooth**. With the charge-only mode turned off, the keyboard uses the USB cable
  and fn is not available there (typing and ⌘ shortcuts still work).
- Tested on one keyboard model (`0x0321`). Other Apple keyboards may need the patch offsets adjusted.
- After re-pairing, or after a Windows update that rebuilds Bluetooth pairings, use
  **Fix fn on Apple keyboard** in the tray menu once (one administrator prompt).

## Build from source

Requirements: the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows.

```powershell
dotnet build MacKeyMapper.sln -c Release
dotnet run -c Release --project MacKeyMapper.SmokeTest   # checks for parsing, updates and translations
.\build-release.ps1                                       # single-file app in publish\win-x64
.\build-package.ps1                                       # Setup.exe + MacKeyMapper-Setup.zip in dist\
```

## Contributing

Issues and pull requests are welcome. Please keep the Windows-only scope and add any new user-visible
text to all three language dictionaries.

## Credits

Made with care by the **NerdWork** team.
**Powered by NerdWork**

## License

MIT. See [LICENSE](LICENSE).
