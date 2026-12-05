@echo off
REM MacKeyMapper - double-click to install. Asks for administrator rights once (UAC).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\Install-NoDriver.ps1" -SkipBuild
