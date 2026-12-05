@echo off
REM MacKeyMapper - double-click to install. Shows a small progress window and asks for administrator rights once (UAC).
start "" powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "%~dp0installer\Install-NoDriver.ps1" -SkipBuild -Gui
exit /b
