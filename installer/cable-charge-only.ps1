#requires -Version 5.1
<#
  cable-charge-only.ps1 - "Cabo só carrega" (charge-only cable mode).

  Over the USB cable the Magic Keyboard switches to a separate USB device whose
  fn key Windows can't see. With this mode on, Windows is told not to install
  Apple keyboards as USB devices (a standard Device Installation Restriction
  policy). The cable then only charges and the keyboard stays on Bluetooth,
  where the fn fix works.

  Uso:
    cable-charge-only.ps1 -Enable     liga o modo (cabo só carrega)
    cable-charge-only.ps1 -Disable    desliga (teclado volta a funcionar pelo cabo)
    cable-charge-only.ps1             mostra o estado
  Pede administrador (UAC) quando precisa mudar algo.
#>
param([switch]$Enable, [switch]$Disable, [switch]$Quiet)

$ErrorActionPreference = 'Stop'

# IDs USB dos Magic Keyboards (Apple VID 05AC): Touch ID 0x0321, Touch ID+Numpad 0x029C/0x029F
$ids = @('USB\VID_05AC&PID_0321', 'USB\VID_05AC&PID_029C', 'USB\VID_05AC&PID_029F')
$key = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeviceInstall\Restrictions'
$listKey = "$key\DenyDeviceIDs"

function Get-DenyList {
    if (-not (Test-Path $listKey)) { return @() }
    $p = Get-ItemProperty $listKey
    @($p.PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' } | ForEach-Object { [string]$_.Value })
}
function Test-Enabled { (Get-DenyList | Where-Object { $ids -contains $_ }).Count -gt 0 }

if (-not $Enable -and -not $Disable) {
    if (Test-Enabled) { 'ON' } else { 'OFF' }
    exit 0
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $a = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" " + ($(if ($Enable) { '-Enable' } else { '-Disable' })) + ' -Quiet'
    $p = Start-Process powershell.exe -Verb RunAs -ArgumentList $a -WindowStyle Hidden -PassThru -Wait
    exit $p.ExitCode
}

$pnputil = Join-Path $env:SystemRoot 'System32\pnputil.exe'

if ($Enable) {
    New-Item $listKey -Force | Out-Null
    $have = Get-DenyList
    $n = 1
    $used = @()
    if (Test-Path $listKey) { $used = @((Get-Item $listKey).Property) }
    foreach ($id in $ids) {
        if ($have -contains $id) { continue }
        while ($used -contains "$n") { $n++ }
        New-ItemProperty $listKey -Name "$n" -Value $id -PropertyType String -Force | Out-Null
        $used += "$n"
    }
    New-ItemProperty $key -Name DenyDeviceIDs -Value 1 -PropertyType DWord -Force | Out-Null
    # 0 = não desinstala nada retroativamente; tiramos só os teclados Apple USB abaixo.
    if (-not (Get-ItemProperty $key -Name DenyDeviceIDsRetroactive -ErrorAction SilentlyContinue)) {
        New-ItemProperty $key -Name DenyDeviceIDsRetroactive -Value 0 -PropertyType DWord -Force | Out-Null
    }
    # Remove a instância USB atual (se o cabo estiver ligado), para o teclado voltar ao Bluetooth.
    Get-PnpDevice -ErrorAction SilentlyContinue | Where-Object {
        $iid = $_.InstanceId
        ($ids | Where-Object { $iid -like "$_\*" }).Count -gt 0
    } | ForEach-Object { & $pnputil /remove-device "$($_.InstanceId)" /subtree 2>&1 | Out-Null }
    if (-not $Quiet) { Write-Host $(switch ((Get-UICulture).TwoLetterISOLanguageName) { 'pt' { 'Cabo só carrega: LIGADO. Se o cabo estiver conectado, desconecte e conecte de novo.' } 'es' { 'Cable solo carga: ACTIVADO. Si el cable está conectado, desconéctalo y vuelve a conectarlo.' } default { 'Charge-only cable: ON. If the cable is plugged in, unplug it and plug it back in.' } }) -ForegroundColor Green }
} else {
    if (Test-Path $listKey) {
        $p = Get-ItemProperty $listKey
        foreach ($prop in $p.PSObject.Properties) {
            if ($prop.Name -like 'PS*') { continue }
            if ($ids -contains [string]$prop.Value) { Remove-ItemProperty $listKey -Name $prop.Name }
        }
        if (-not (Get-Item $listKey).Property) {
            Remove-Item $listKey -Force
            Remove-ItemProperty $key -Name DenyDeviceIDs, DenyDeviceIDsRetroactive -ErrorAction SilentlyContinue
        }
    }
    & $pnputil /scan-devices 2>&1 | Out-Null
    if (-not $Quiet) { Write-Host $(switch ((Get-UICulture).TwoLetterISOLanguageName) { 'pt' { 'Cabo só carrega: DESLIGADO. Reconecte o cabo para usar o teclado pela USB.' } 'es' { 'Cable solo carga: DESACTIVADO. Vuelve a conectar el cable para usar el teclado por USB.' } default { 'Charge-only cable: OFF. Reconnect the cable to use the keyboard over USB.' } }) -ForegroundColor Green }
}
exit 0
