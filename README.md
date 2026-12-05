# MacKeyMapper

**Use your Apple Magic Keyboard (with Touch ID) on Windows the way you would on a Mac, for free.**

MacKeyMapper is a small background app for Windows that makes the keys Windows does not understand
on an Apple keyboard work as expected:

- **fn + F1…F12** keep sending F1…F12, and **F1…F12** alone control brightness, media and volume, like on a Mac
- **fn + Delete** works as forward delete
- **Globe / fn key** alone opens the Windows emoji panel (`Win + .`)
- **Lock button** (the one that replaces Touch ID) locks the PC
- Optional **Mac-style shortcuts**: `⌘C/⌘V/⌘X/⌘A/⌘Z/⌘S…`, `⌘Q` (close), `⌘←/→` (line start/end), `⌘⇧3/⌘⇧4` (screenshots), `⌥` word navigation
- A **battery icon** in the system tray with the keyboard's charge level, and a bolt while the cable is charging it
- **fn keeps working while charging**: the USB cable only charges and the keyboard stays on Bluetooth ("charge-only cable", on by default, can be turned off)
- Everything can be mapped to other actions from the settings window

It runs in the system tray and needs no subscription, no license key and no account.

> **Not affiliated with Apple.** "Apple" and "Magic Keyboard" are trademarks of Apple Inc.

---

## Requirements

- Windows 10 or Windows 11 (64-bit)
- An Apple Magic Keyboard with Touch ID, connected by **Bluetooth** (tested on the 2024 model, product ID `0x0321`)
- Administrator rights **once**, during installation

Secure Boot can stay **on**. Test mode is **not** needed and no kernel driver is installed.

## Install

1. Go to the [Releases](../../releases) page and download **`MacKeyMapper-Setup.zip`**.
2. Extract the zip to any folder (right-click → **Extract All**).
3. Double-click **`Setup.exe`** and accept the Windows administrator prompt (UAC) once.
4. A small progress window shows each step. When it says "Pronto!", click **Concluir**.
   MacKeyMapper opens and stays in the tray.

That's it. No terminal, no commands, no console windows.

> **Windows SmartScreen:** because `Setup.exe` is not code-signed yet, Windows may show
> "Windows protected your PC" the first time. Click **More info → Run anyway**. The source code of
> `Setup.exe` is in [`setup/SetupLauncher.cs`](setup/SetupLauncher.cs); it only starts the installer
> script in `installer/`.

If the keyboard does not respond to fn right after installing, restart the PC once.

## Adding a new keyboard or re-pairing

The fn fix is stored per paired keyboard. If you pair a new Magic Keyboard, or re-pair the same one,
MacKeyMapper notices it and shows a notice in the tray. Click **"Ajustar fn do teclado Apple"**
(*Fix fn on Apple keyboard*) in the tray menu and accept the Windows administrator prompt (UAC);
the fix is applied in a few seconds.

## Charging over the USB cable

When you plug the USB-C cable in, the Magic Keyboard normally switches from Bluetooth to a separate
USB connection, and on that connection Windows hides the fn key from every app. To keep fn working,
MacKeyMapper turns on **"Cabo só carrega"** (*charge-only cable*) during installation: it uses a
standard Windows device-installation policy so Apple keyboards are not installed as USB devices.
The cable then only charges, the keyboard stays on Bluetooth, and the tray icon shows the charging bolt.

- If the cable was already plugged in when you turned it on, unplug it and plug it back in once.
- Bluetooth must be on to type while charging.
- To use the keyboard over the cable instead (without fn), turn off **"Cabo só carrega"** in the app
  window or the tray menu (asks for administrator rights). Uninstalling also turns it off.

## Updates

MacKeyMapper checks this repository's [Releases](../../releases) when it starts and once a day.
When a newer version is published, a tray notice appears; click it (or **"Atualizar para a versão…"**
in the tray menu), confirm, and accept the administrator prompt. The app downloads the new
`MacKeyMapper-Setup.zip` from GitHub, checks its SHA-256, installs it and restarts, keeping your settings.
The check is an anonymous request to the public GitHub API; no personal data is sent. You can turn the
notice off with **"Avisar sobre novas versões"** in the tray menu.

## Uninstall

Open **Settings → Apps → Installed apps**, find **MacKeyMapper** (publisher NerdWork) and click
**Uninstall**. It also turns "Cabo só carrega" off. Restart the PC afterwards to restore the default
fn behaviour.

## How it works (short version)

Apple keyboards send the `fn` key and the lock button through a vendor-specific HID usage that Windows
ignores. MacKeyMapper rewrites the cached Bluetooth HID report descriptor of your keyboard so those two
keys are reported as standard **F24** (fn) and **F23** (lock). Windows then delivers them as ordinary keys,
and a normal keyboard hook reads them. Because no kernel driver is involved, the app works with
**Secure Boot on**, needs no test-signing and no code-signing certificate.

Related files:

- `MacKeyMapper.Core/FnDescriptorPatch.cs` – detects whether the descriptor fix is applied
- `MacKeyMapper.Core/AppleKeyboardWatcher.cs` – watches for new or re-paired Apple keyboards
- `tools/hid-probe/patch-fn-lock.ps1` – applies (or restores) the descriptor fix
- `MacKeyMapper.Core/CableChargeOnly.cs` and `installer/cable-charge-only.ps1` – the charge-only cable mode
- `MacKeyMapper.Core/BatteryReader.cs` – battery level and charging state from the keyboard's Bluetooth battery report
- `installer/` – installer and uninstaller

## Limitations

- The fn fix works over **Bluetooth**. With "Cabo só carrega" turned off, the keyboard uses the USB cable
  and the fn key is not available there (typing and the ⌘ shortcuts still work).
- Tested on one keyboard model (`0x0321`). Other Apple keyboards may need the patch offsets adjusted.
- After re-pairing, or a Windows update that rebuilds Bluetooth pairings, use "Ajustar fn do teclado Apple"
  from the tray menu once (one administrator prompt).

## Build from source

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows.

```powershell
dotnet build MacKeyMapper.sln -c Release
dotnet run -c Release --project MacKeyMapper.SmokeTest   # unit-style checks
.\build-release.ps1                                       # single-file exe in publish\win-x64
.\build-package.ps1                                       # Setup.exe + release zip in dist\
```

## Credits

Made by the **NerdWork** team. **Powered by NerdWork** (also shown in the app window and tray menu).

## License

MIT. See [LICENSE](LICENSE).
