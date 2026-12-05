$ErrorActionPreference = 'Continue'
# Removes MacKeyMapper (no-driver mode). Asks for administrator rights.
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Start-Process powershell.exe -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    exit
}
Get-Process 'MacKeyMapper.UI' -ErrorAction SilentlyContinue | Stop-Process -Force
Unregister-ScheduledTask -TaskName 'AutoPatchFn' -TaskPath '\MacKeyMapper\' -Confirm:$false -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'MacKeyMapper.lnk') -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:ProgramFiles 'MacKeyMapper') -Recurse -Force -ErrorAction SilentlyContinue
Write-Host 'MacKeyMapper removed. Restart the PC to restore the default fn key behaviour.' -ForegroundColor Green
Write-Host 'Press Enter to close.'
Read-Host | Out-Null
