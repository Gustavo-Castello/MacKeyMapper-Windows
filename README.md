# MacKeyMapper

**Use your Apple Magic Keyboard (with Touch ID) on Windows the way you would on a Mac, for free.**

MacKeyMapper is a small background app for Windows that makes the keys Windows does not understand
on an Apple keyboard work as expected:

- **fn + F1…F12** keep sending F1…F12, and **F1…F12** alone control brightness, media and volume, like on a Mac
- **fn + Delete** works as forward delete
- **Globe / fn key** alone opens the Windows emoji panel (`Win + .`)
- **Lock button** (the one that replaces Touch ID) locks the PC
- Optional **Mac-style shortcuts**: `⌘C/⌘V/⌘X/⌘A/⌘Z/⌘S…`, `⌘Q` (close), `⌘←/→` (line start/end), `⌘⇧3/⌘⇧4` (screenshots), `⌥` word navigation
- A **battery icon** in the system tray with the keyboard's charge level (Bluetooth)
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
2. Extract the zip to any folder (for example, your Desktop).
3. Double-click **`Setup.cmd`** and accept the Windows administrator prompt (UAC) once.
4. Wait for the "installation complete" message. MacKeyMapper opens and stays in the tray.

That's it. No terminal, no commands.

If the keyboard does not respond to fn right after installing, restart the PC once.

## Adding a new keyboard or re-pairing

The fn fix is stored per paired keyboard. If you pair a new Magic Keyboard, or re-pair the same one,
MacKeyMapper notices it automatically and applies the fix in the background, then shows a small
notice in the tray. You can also force it from the tray menu: **"Ajustar fn do teclado Apple"**
(*Fix fn on Apple keyboard*).

## Uninstall

Double-click **`installer\Desinstalar-MacKeyMapper.cmd`** in the folder you extracted (it asks for administrator rights once).
Restart the PC afterwards to restore the default fn behaviour.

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
- `installer/` – installer, uninstaller and the scheduled task that re-applies the fix without a UAC prompt

## Limitations

- The fn fix works over **Bluetooth**. Over the **USB-C cable** the fn key is not available in this version
  (typing and the ⌘ shortcuts still work).
- Tested on one keyboard model (`0x0321`). Other Apple keyboards may need the patch offsets adjusted.
- After a Windows update that rebuilds Bluetooth pairings, the automatic re-apply runs on the next connection.

## Build from source

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows.

```powershell
dotnet build MacKeyMapper.sln -c Release
dotnet run -c Release --project MacKeyMapper.SmokeTest   # unit-style checks
.\build-release.ps1                                       # single-file exe in publish\win-x64
```

## Credits

Made by the **NerdWork** team. Powered by NerdWork.

## License

MIT. See [LICENSE](LICENSE).
