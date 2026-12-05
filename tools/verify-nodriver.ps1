#requires -Version 5.1
<#
  verify-nodriver.ps1 - confere se a maquina esta no modo "sem driver":
  Secure Boot ligado, test signing desligado, filtro MacKeyFilter removido
  e descritor HID do Magic Keyboard ajustado (fn=F24, Lock=F23).

  Nao altera nada. Rode depois de reiniciar com o Secure Boot ligado.

  Uso:
    powershell -ExecutionPolicy Bypass -File tools\verify-nodriver.ps1
#>
param([switch]$NoPause)

$ErrorActionPreference = 'Continue'
$ok = $true

function Check([string]$label, [bool]$condition, [string]$detail = '') {
    $tag = if ($condition) { 'OK  ' } else { 'FALHA' }
    $color = if ($condition) { 'Green' } else { 'Red' }
    Write-Host ("  [{0}] {1}{2}" -f $tag, $label, $(if ($detail) { " - $detail" } else { '' })) -ForegroundColor $color
    if (-not $condition) { $script:ok = $false }
}

Write-Host ""
Write-Host "=== Verificacao: modo sem driver ===" -ForegroundColor Cyan

# --- Secure Boot ---------------------------------------------------------
$sb = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\SecureBoot\State' `
        -Name UEFISecureBootEnabled -ErrorAction SilentlyContinue).UEFISecureBootEnabled
Check "Secure Boot ligado" ($sb -eq 1) "UEFISecureBootEnabled=$sb"

# --- Test signing --------------------------------------------------------
$bcd = (& bcdedit.exe /enum '{current}' 2>&1 | Out-String)
if ($LASTEXITCODE -ne 0) { $bcd = (& bcdedit.exe /enum 2>&1 | Out-String) }
$testsigning = $bcd -match 'testsigning\s+Yes'
Check "Test signing desligado" (-not $testsigning) $(if ($testsigning) { 'ainda Yes' } else { 'No' })

# --- Driver/service ------------------------------------------------------
$svc = & sc.exe query MacKeyFilter 2>&1 | Out-String
$svcGone = $svc -match '1060'
Check "Servico MacKeyFilter removido" $svcGone $(if ($svcGone) { 'nao existe' } else { 'AINDA EXISTE' })

$sys = Join-Path $env:SystemRoot 'System32\drivers\MacKeyFilter.sys'
Check "Arquivo MacKeyFilter.sys removido" (-not (Test-Path $sys)) $sys

$col01 = Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue |
    Where-Object { $_.InstanceId -like '*VID&0001004C_PID&0321&COL01*' } |
    Select-Object -First 1
if ($col01) {
    $lower = (Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Enum\$($col01.InstanceId)" `
                -Name LowerFilters -ErrorAction SilentlyContinue).LowerFilters
    $attached = $lower -and ($lower -contains 'MacKeyFilter')
    Check "Filtro fora da COL01" (-not $attached) $(if ($attached) { 'MacKeyFilter ainda em LowerFilters' } else { 'sem LowerFilters' })
    Check "Teclado presente e OK" ($col01.Status -eq 'OK') "$($col01.Status)"
} else {
    Write-Host "  [AVISO] teclado PID 0x0321 nao esta conectado agora." -ForegroundColor Yellow
}

# --- Descritor HID em cache ---------------------------------------------
$devRoot = 'HKLM:\SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices'
$fnPatched = $false
$lockPatched = $false
foreach ($k in Get-ChildItem $devRoot -ErrorAction SilentlyContinue) {
    $p = Get-ItemProperty $k.PSPath -ErrorAction SilentlyContinue
    if ($p.VID -ne 0x4C -or $p.PID -ne 0x321) { continue }
    foreach ($sub in 'CachedServices','DynamicCachedServices') {
        $sk = Join-Path $k.PSPath $sub
        if (-not (Test-Path $sk)) { continue }
        $item = Get-Item $sk
        foreach ($vn in $item.GetValueNames()) {
            $val = $item.GetValue($vn)
            if ($val -isnot [byte[]] -or $val.Length -lt 100) { continue }
            if ([System.BitConverter]::ToString($val) -match '06-07-00-09-73-81-02') { $fnPatched = $true }
            if ([System.BitConverter]::ToString($val) -match '05-07-09-72-95-01-75-01-81-02') { $lockPatched = $true }
        }
    }
}
Check "Descritor: fn -> F24 aplicado" $fnPatched
Check "Descritor: Lock -> F23 aplicado" $lockPatched

# --- App ----------------------------------------------------------------
$app = Get-Process -Name MacKeyMapper.UI -ErrorAction SilentlyContinue | Select-Object -First 1
Check "MacKeyMapper em execucao" ($null -ne $app) $(if ($app) { "PID $($app.Id)" } else { 'nao esta rodando' })

Write-Host ""
if ($ok) {
    Write-Host "TUDO CERTO: Secure Boot ligado, sem driver, fn/Lock pelo descritor." -ForegroundColor Green
} else {
    Write-Host "Ha itens acima para corrigir." -ForegroundColor Yellow
}
Write-Host ""
if (-not $NoPause) { Read-Host "Pressione Enter para fechar" | Out-Null }
