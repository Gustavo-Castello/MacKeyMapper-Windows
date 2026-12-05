#requires -Version 5.1
<#
  patch-fn-lock.ps1 - habilita Fn e Lock do Magic Keyboard 2024 (PID 0x0321)
  sem driver, reescrevendo o descritor HID em cache do Bluetooth.

  O Windows guarda o descritor de report HID do teclado em:
    HKLM\SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices\<MAC>\CachedServices
    HKLM\SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices\<MAC>\DynamicCachedServices

  No descritor do A2449/A2520 (2024), o bit do Fn e o bit do Lock sao usos
  vendor/consumer que o kbdhid descarta:
    Fn   = 06 01 FF 09 03 81 02   (Usage Page 0xFF01, Usage 0x03)
    Lock = 05 0C 09 40 ...        (Consumer 0x40)
  Trocamos, no mesmo tamanho, por usos padrao de teclado:
    Fn   -> 06 07 00 09 73 81 02  (Keyboard 0x73 = F24)
    Lock -> 05 07 09 72 ...       (Keyboard 0x72 = F23)

  Uso:
    powershell -ExecutionPolicy Bypass -File tools\hid-probe\patch-fn-lock.ps1
    powershell -ExecutionPolicy Bypass -File tools\hid-probe\patch-fn-lock.ps1 -Restore
#>
param(
    [switch]$Restore,
    [string]$Mac = "",
    [switch]$NoPause
)

$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $argList = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    if ($Restore) { $argList += " -Restore" }
    if ($Mac) { $argList += " -Mac `"$Mac`"" }
    if ($NoPause) { $argList += " -NoPause" }
    Start-Process powershell.exe -Verb RunAs -ArgumentList $argList
    exit
}

$devRoot = 'HKLM:\SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices'
$outDir = Join-Path $env:ProgramData 'MacKeyMapper\logs'
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
$logPath = Join-Path $outDir 'patch-fn-lock.log'
try { Start-Transcript -Path $logPath -Force | Out-Null } catch { }

$origFn = [byte[]](0x06,0x01,0xFF,0x09,0x03,0x81,0x02)
$newFn = [byte[]](0x06,0x07,0x00,0x09,0x73,0x81,0x02)
$origLock = [byte[]](0x05,0x0C,0x09,0x40,0x95,0x01,0x75,0x01,0x81,0x02)
$newLock = [byte[]](0x05,0x07,0x09,0x72,0x95,0x01,0x75,0x01,0x81,0x02)

function Find-Bytes([byte[]]$hay, [byte[]]$needle) {
    for ($i = 0; $i -le $hay.Length - $needle.Length; $i++) {
        $ok = $true
        for ($j = 0; $j -lt $needle.Length; $j++) {
            if ($hay[$i + $j] -ne $needle[$j]) { $ok = $false; break }
        }
        if ($ok) { return $i }
    }
    return -1
}

function Get-Keyboards {
    $list = @()
    foreach ($k in Get-ChildItem $devRoot) {
        $p = Get-ItemProperty $k.PSPath -ErrorAction SilentlyContinue
        if ($p.VID -eq 0x4C -and $p.PID -eq 0x321) {
            if ($Mac -and $k.PSChildName -ne $Mac) { continue }
            $list += $k
        }
    }
    return $list
}

function Restart-Keyboard {
    $dev = Get-PnpDevice -PresentOnly |
        Where-Object { $_.InstanceId -like 'BTHENUM\{00001124*VID&0001004C_PID&0321*' } |
        Select-Object -First 1
    if (-not $dev) {
        Write-Host "Teclado nao conectado agora; a mudanca vale na proxima conexao." -ForegroundColor Yellow
        return
    }
    Write-Host "Reiniciando o teclado (ele fica sem digitar por alguns segundos)..."
    pnputil.exe /restart-device "$($dev.InstanceId)" | Out-Host
}

try {
    $kbds = @(Get-Keyboards)
    if (-not $kbds) { throw "Nenhum Magic Keyboard PID 0x0321 encontrado no registro (Mac='$Mac')." }

    foreach ($kbd in $kbds) {
        $mac = $kbd.PSChildName
        $backup = Join-Path $outDir "bthport-$mac.reg"

        if ($Restore) {
            if (-not (Test-Path $backup)) { throw "Backup nao encontrado: $backup" }
            reg.exe import "$backup" | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "Falha ao importar $backup" }
            Write-Host "[$mac] descritor restaurado de $backup" -ForegroundColor Green
            continue
        }

        if (-not (Test-Path $backup)) {
            reg.exe export $kbd.Name "$backup" /y | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "Nao foi possivel salvar o backup: $backup" }
            Write-Host "[$mac] backup: $backup"
        }

        $fnPatched = 0; $lockPatched = 0; $already = 0
        foreach ($sub in 'CachedServices','DynamicCachedServices') {
            $key = Join-Path $kbd.PSPath $sub
            if (-not (Test-Path $key)) { continue }
            $item = Get-Item $key
            foreach ($vn in $item.GetValueNames()) {
                $val = $item.GetValue($vn)
                if ($val -isnot [byte[]] -or $val.Length -lt 100) { continue }

                $changed = $false
                $i = Find-Bytes $val $origFn
                if ($i -ge 0) {
                    [Array]::Copy($newFn, 0, $val, $i, $newFn.Length)
                    $fnPatched++; $changed = $true
                } elseif ((Find-Bytes $val $newFn) -ge 0) {
                    $already++
                }
                $j = Find-Bytes $val $origLock
                if ($j -ge 0) {
                    [Array]::Copy($newLock, 0, $val, $j, $newLock.Length)
                    $lockPatched++; $changed = $true
                }
                if ($changed) {
                    Set-ItemProperty -Path $key -Name $vn -Value $val -Type Binary
                }
            }
        }
        Write-Host ("[{0}] Fn->F24: {1}  Lock->F23: {2}  ja aplicado: {3}" -f $mac, $fnPatched, $lockPatched, $already) -ForegroundColor Green
        if ($fnPatched -eq 0 -and $already -eq 0) {
            throw "Os bytes esperados do Fn nao foram encontrados; nada foi alterado."
        }
    }

    Restart-Keyboard
    Write-Host ""
    Write-Host "Pronto. Se o Fn/Lock ainda nao responder, reinicie o PC (o stack Bluetooth le o cache no boot)." -ForegroundColor Cyan
} catch {
    Write-Host "ERRO: $_" -ForegroundColor Red
}
Write-Host ""
try { Stop-Transcript | Out-Null } catch { }
if (-not $NoPause) { Read-Host "Pressione Enter para fechar" }
