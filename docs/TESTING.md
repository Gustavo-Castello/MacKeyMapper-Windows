# Testing NerdKeys

NerdKeys is tested in two layers: automated checks that run on every change, and a short manual
script for the parts that need a real Apple keyboard, Bluetooth and Windows.

## Automated checks

Run them locally with the .NET 10 SDK:

```powershell
dotnet build NerdKeys.sln -c Release
dotnet run -c Release --no-build --project NerdKeys.SmokeTest
powershell -NoProfile -File tools\ci\check-scripts.ps1
.\build-package.ps1
```

`NerdKeys.SmokeTest` prints one `PASS`/`FAIL` line per check and exits with code 1 if anything fails.
It covers:

| Area | What is checked |
| --- | --- |
| Remapping | suppression, enabled/disabled maps, reload, the fn layer (*always*, *only without fn*, *only with fn*), fn + Delete |
| fn and Lock | F24/F23 tracking, fn tap vs. fn held vs. fn + another key, raw HID reports captured from a real keyboard |
| ⌘ shortcuts | base and full Mac mode resolution (⌘C, ⌘Q, ⌘←, ⌘⇧3, ⌘Tab…) |
| Actions | every action type has a catalog entry and an implementation; media keys; native `INPUT` layout |
| Settings | save/load round-trip, defaults, old files without newer fields, atomic save, damaged-file recovery with a backup copy |
| Battery | reading the Bluetooth battery report: percentage, charging and external-power bits, full charge without cable |
| Updates | tag parsing, newer/older/pre-release, missing asset, non-GitHub or plain-HTTP URLs, missing or malformed SHA-256 |
| Move from MacKeyMapper | settings and backups copied to the new folder, NerdKeys settings never overwritten, old folder kept, Start with Windows moved to the new entry, release still ships `MacKeyMapper-Setup.zip` |
| Theme | light/dark choice (Automatic follows Windows), both palettes define the same colors, WCAG contrast of text, links and buttons, theme colors used dynamically |
| Translations | English, Português and Español have exactly the same keys, the same `{0}` placeholders, and no empty texts |
| Error log | writes source, message and version; rotates at 512 KB; never throws |
| Single instance | the second copy does not start, signals the first one, and a new copy can start after the first exits |

`tools\ci\check-scripts.ps1` parses every PowerShell script with Windows PowerShell 5.1, the version that
runs the installer on users' PCs.

GitHub Actions runs all of the above on every push and pull request
([`.github/workflows/build.yml`](../.github/workflows/build.yml)) and uploads the installer package as a build
artifact. Pushing a `vX.Y.Z` tag runs the same checks, builds the package from the tagged source and publishes
the release with notes from [`CHANGELOG.md`](../CHANGELOG.md)
([`.github/workflows/release.yml`](../.github/workflows/release.yml)).

## Manual test script

Run this before a release, on a PC with an Apple Magic Keyboard with Touch ID paired over Bluetooth.
Each step lists the expected result.

### Install and start
1. Run `Setup.exe` from a freshly extracted `NerdKeys-Setup.zip`. → Progress window, then **Done!**; the app
   opens in the tray; NerdKeys appears in **Settings → Apps → Installed apps** with the new version.
2. Open NerdKeys again from the Start menu while it is running. → The settings window of the running copy
   comes to the front. Task Manager shows **one** `NerdKeys.exe`.
3. Press F12 (volume up) once. → Volume goes up **one** step.

### Keys
4. F1 / F2. → Monitor brightness changes (on monitors with DDC/CI) and the brightness indicator appears above the taskbar.
5. F7 / F8 / F9, F10 / F11 / F12. → Media previous / play-pause / next, mute / volume down / volume up.
6. fn + F1 … fn + F12. → Plain F1 … F12 (try F5 in a browser).
7. fn alone. → Emoji panel. fn + Delete → forward delete.
8. Lock button (Touch ID). → The PC locks.
9. Tray → **Mac-style shortcuts** on: ⌘C / ⌘V in Notepad copy and paste; ⌘⇧4 opens the snipping tool. Turn it off again.

### Battery and cable
With charge-only mode on, the keyboard never connects over USB: the percentage and the charging state both
come from the Bluetooth battery report. Check that they follow the cable:

10. Cable unplugged. → The tray battery icon and the app header show the percentage, with no bolt. Compare it with
    the percentage shown in **Settings → Bluetooth & devices** (they should match within a few percent).
11. Plug in the USB-C cable. → Within about 3 seconds the bolt appears ("charging", or "on cable, fully charged"
    at 100%). fn still works, and Device Manager shows no new USB keyboard.
12. Unplug the cable. → Within about 3 seconds the bolt disappears and the percentage stays.
13. Turn charge-only mode off, then plug the cable in. → The keyboard switches to USB, the icon shows charging,
    and fn stops working (expected). Turn charge-only mode back on and replug the cable.

### Layout and theme
14. Main window in Português and Español (**Language**, then restart). → Table headers and cells are not cut
    off (Ativo/Activo, fn "sempre"/"siempre", Suprimir). Language and Appearance show the title and description on
    top and a full-width list below.
15. Open the main window at its default size. → No scroll bar on the right (Quick settings fit, **Open settings
    folder** visible) and no horizontal scroll bar under the table. Then make the window as short as it goes. →
    The Quick settings panel scrolls and **Open settings folder** can be reached.
16. **Appearance → Dark**. → The window turns dark at once (title bar, table, lists, check boxes, scroll bars);
    the add/edit dialog opens dark too. All text is readable.
17. **Appearance → Automatic**, then switch Windows between light and dark (**Settings → Personalization →
    Colors → Choose your mode**). → NerdKeys follows within a second. After restarting the app the tray
    menu follows the theme as well.

### Robustness
18. Exit the app. Open the settings folder (`%APPDATA%\NerdKeys`), replace the content of `appsettings.json`
    with `{ broken`, and start NerdKeys. → A tray notice says the defaults were restored and names the
    `appsettings.corrupt-<date>.json` copy, which contains `{ broken`.
19. Tray → **Report a problem…** → The GitHub issue form opens in the browser.

### Update and uninstall
20. With the previous version installed, tray → **Check for updates**. → Offers the new version; accepting it
    downloads, asks for administrator rights once, reinstalls and restarts the app with the settings kept.
21. Uninstall from **Settings → Apps → Installed apps**. → App removed, charge-only mode turned off.
    After a restart, fn behaves like before installing.

### Move from MacKeyMapper (3.0.0)
22. With MacKeyMapper 2.1.0 to 2.3.1 installed and **Start with Windows** on, tray → **Check for updates**. →
    Offers NerdKeys 3.0.0; accepting it installs it and NerdKeys opens in the tray.
23. After the update: mappings, language, appearance and the toggles are the same as before; `%APPDATA%\NerdKeys`
    has `appsettings.json` and `%APPDATA%\MacKeyMapper` is still there.
24. `C:\Program Files\MacKeyMapper`, the MacKeyMapper Start menu shortcut and the MacKeyMapper entry in
    **Installed apps** are gone; NerdKeys is listed instead.
25. Task Manager → **Startup apps** shows NerdKeys (not MacKeyMapper). Sign out and back in. → NerdKeys starts.
26. Tray → **Fix fn on Apple keyboard**. → Works (scheduled task `\NerdKeys\AutoPatchFn`).
