param([switch]$Quiet)   # -Quiet: sem console (Setup.exe /uninstall); avisa com uma caixa de mensagem no fim
$ErrorActionPreference = 'Continue'
# Removes NerdKeys (no-driver mode). Asks for administrator rights.
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $a = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    if ($Quiet) { $a = '-WindowStyle Hidden ' + $a + ' -Quiet' }
    Start-Process powershell.exe -Verb RunAs -ArgumentList $a
    exit
}
$installDir = Join-Path $env:ProgramFiles 'NerdKeys'

# Setup.exe /uninstall roda de dentro da pasta do app: espera ele sair antes de apagar.
for ($i = 0; $i -lt 20; $i++) {
    $busy = Get-Process Setup -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path -like "$installDir\*" }
    if (-not $busy) { break }
    Start-Sleep -Milliseconds 500
}

Get-Process 'NerdKeys', 'MacKeyMapper.UI' -ErrorAction SilentlyContinue | Stop-Process -Force
# Turn off "charge-only cable" so the keyboard works over USB again.
$cable = Join-Path $installDir 'tools\cable-charge-only.ps1'
if (-not (Test-Path $cable)) { $cable = Join-Path $PSScriptRoot 'cable-charge-only.ps1' }
if (Test-Path $cable) { & $cable -Disable -Quiet }
# Remove o NerdKeys e qualquer resto do nome antigo (MacKeyMapper, ate a 2.3.1):
# tarefa agendada, atalho, entrada em "Aplicativos instalados" e "Iniciar com o Windows".
foreach ($n in 'NerdKeys', 'MacKeyMapper') {
    Unregister-ScheduledTask -TaskName 'AutoPatchFn' -TaskPath "\$n\" -Confirm:$false -ErrorAction SilentlyContinue
    try { $ts = New-Object -ComObject Schedule.Service; $ts.Connect(); $ts.GetFolder('\').DeleteFolder($n, 0) } catch { }
    Remove-Item (Join-Path ([Environment]::GetFolderPath('CommonPrograms')) "$n.lnk") -Force -ErrorAction SilentlyContinue
    Remove-Item "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\$n" -Recurse -Force -ErrorAction SilentlyContinue
    Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name $n -ErrorAction SilentlyContinue
}
Start-Sleep -Milliseconds 500
Remove-Item $installDir -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:ProgramFiles 'MacKeyMapper') -Recurse -Force -ErrorAction SilentlyContinue

# Textos no idioma do Windows (pt, en ou es; outros caem em ingles).
$lang = (Get-UICulture).TwoLetterISOLanguageName
$msg = switch ($lang) {
    'pt' { 'NerdKeys foi removido. Reinicie o PC para a tecla fn voltar ao comportamento padrão. Se o cabo do teclado estiver conectado, desconecte e conecte de novo.' }
    'es' { 'NerdKeys se eliminó. Reinicia el PC para que la tecla fn vuelva al comportamiento normal. Si el cable del teclado está conectado, desconéctalo y vuelve a conectarlo.' }
    default { 'NerdKeys was removed. Restart the PC to restore the default fn key behaviour. If the keyboard cable is plugged in, unplug it and plug it back in.' }
}
$pressEnter = switch ($lang) { 'pt' { 'Pressione Enter para fechar.' } 'es' { 'Pulsa Enter para cerrar.' } default { 'Press Enter to close.' } }
if ($Quiet) {
    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.MessageBox]::Show($msg, 'NerdKeys', 'OK', 'Information') | Out-Null
} else {
    Write-Host $msg -ForegroundColor Green
    Write-Host $pressEnter
    Read-Host | Out-Null
}
