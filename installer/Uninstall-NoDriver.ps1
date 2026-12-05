param([switch]$Quiet)   # -Quiet: sem console (Setup.exe /uninstall); avisa com uma caixa de mensagem no fim
$ErrorActionPreference = 'Continue'
# Removes MacKeyMapper (no-driver mode). Asks for administrator rights.
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $a = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    if ($Quiet) { $a = '-WindowStyle Hidden ' + $a + ' -Quiet' }
    Start-Process powershell.exe -Verb RunAs -ArgumentList $a
    exit
}
$installDir = Join-Path $env:ProgramFiles 'MacKeyMapper'

# Setup.exe /uninstall roda de dentro da pasta do app: espera ele sair antes de apagar.
for ($i = 0; $i -lt 20; $i++) {
    $busy = Get-Process Setup -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path -like "$installDir\*" }
    if (-not $busy) { break }
    Start-Sleep -Milliseconds 500
}

Get-Process 'MacKeyMapper.UI' -ErrorAction SilentlyContinue | Stop-Process -Force
# Turn off "charge-only cable" so the keyboard works over USB again.
$cable = Join-Path $installDir 'tools\cable-charge-only.ps1'
if (-not (Test-Path $cable)) { $cable = Join-Path $PSScriptRoot 'cable-charge-only.ps1' }
if (Test-Path $cable) { & $cable -Disable -Quiet }
Unregister-ScheduledTask -TaskName 'AutoPatchFn' -TaskPath '\MacKeyMapper\' -Confirm:$false -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'MacKeyMapper.lnk') -Force -ErrorAction SilentlyContinue
Remove-Item 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\MacKeyMapper' -Recurse -Force -ErrorAction SilentlyContinue
# "Iniciar com o Windows" (Run do usuário) - remove se apontar para o app
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'MacKeyMapper' -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500
Remove-Item $installDir -Recurse -Force -ErrorAction SilentlyContinue

$msg = 'MacKeyMapper foi removido. Reinicie o PC para a tecla fn voltar ao comportamento padrão. Se o cabo do teclado estiver conectado, desconecte e conecte de novo.'
if ($Quiet) {
    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.MessageBox]::Show($msg, 'MacKeyMapper', 'OK', 'Information') | Out-Null
} else {
    Write-Host 'MacKeyMapper removed. Restart the PC to restore the default fn key behaviour.' -ForegroundColor Green
    Write-Host 'Press Enter to close.'
    Read-Host | Out-Null
}
