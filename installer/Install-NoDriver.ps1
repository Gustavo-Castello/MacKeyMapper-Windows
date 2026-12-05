#requires -Version 5.1
<#
  Install-NoDriver.ps1 - instalador do MacKeyMapper no MODO SEM DRIVER.

  NAO instala driver de kernel, NAO pede para desligar o Secure Boot nem ligar o
  modo teste. Em vez disso:
    1. (opcional) compila o app em single-file;
    2. copia o app para "Program Files\MacKeyMapper\app";
    3. copia as ferramentas (patch do descritor) para "...\MacKeyMapper\tools";
    4. remove qualquer resto do driver antigo (filtro/servico/.sys), se houver;
    5. aplica o patch do descritor HID (fn->F24, Lock->F23) nos teclados pareados;
    6. registra a tarefa de sistema que reaplica o patch sozinho (sem UAC) quando
       um teclado Apple novo/re-pareado aparecer;
    7. liga o modo "cabo so carrega" (o teclado fica no Bluetooth enquanto carrega,
       para o fn continuar funcionando; desligavel no app);
    8. cria o atalho no Menu Iniciar e abre o app.

  Precisa de administrador (uma vez). Uso:
    powershell -ExecutionPolicy Bypass -File installer\Install-NoDriver.ps1
    ... -SkipBuild        (usa a saida ja existente em publish\win-x64)
    ... -NoLaunch         (nao abre o app ao final)
    ... -KeepUsb          (nao liga o modo "cabo so carrega")
    ... -Update           (atualizacao pelo app: mantem a escolha atual do "cabo so carrega")
#>
param(
    [switch]$SkipBuild,
    [switch]$NoLaunch,
    [switch]$KeepUsb,
    [switch]$Update
)

$ErrorActionPreference = 'Stop'

# --- Elevacao -------------------------------------------------------------
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $a = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    if ($SkipBuild) { $a += ' -SkipBuild' }
    if ($NoLaunch)  { $a += ' -NoLaunch' }
    if ($KeepUsb)   { $a += ' -KeepUsb' }
    if ($Update)    { $a += ' -Update' }
    Start-Process powershell.exe -Verb RunAs -ArgumentList $a
    exit
}

function Step($t) { Write-Host "`n=== $t ===" -ForegroundColor Cyan }
function Ok($t)   { Write-Host "  [OK] $t" -ForegroundColor Green }
function Warn($t) { Write-Host "  [!]  $t" -ForegroundColor Yellow }

$repo       = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$installDir = Join-Path $env:ProgramFiles 'MacKeyMapper'
$appDir     = Join-Path $installDir 'app'
$toolsDir   = Join-Path $installDir 'tools'
$exe        = Join-Path $appDir 'MacKeyMapper.UI.exe'
$patchSrc   = Join-Path $repo 'tools\hid-probe\patch-fn-lock.ps1'
$verifySrc  = Join-Path $repo 'tools\verify-nodriver.ps1'
$regTask    = Join-Path $repo 'installer\register-autopatch.ps1'
$cableSrc   = Join-Path $repo 'installer\cable-charge-only.ps1'

# --- 1. Compila (single-file) --------------------------------------------
$publish = Join-Path $repo 'publish\win-x64'
if (-not $SkipBuild) {
    Step 'Compilando o app (single-file)'
    & (Join-Path $repo 'build-release.ps1') | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar (build-release.ps1 retornou $LASTEXITCODE)." }
    Ok 'Compilado'
}
if (-not (Test-Path (Join-Path $publish 'MacKeyMapper.UI.exe'))) {
    throw "Nao encontrei o app compilado em $publish. Rode sem -SkipBuild."
}

# --- 2. Encerra instancias em execucao -----------------------------------
Step 'Encerrando o app (se estiver aberto)'
Get-Process 'MacKeyMapper.UI' -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 800
Ok 'Pronto'

# --- 3. Copia app + ferramentas ------------------------------------------
Step 'Copiando arquivos'
New-Item -ItemType Directory -Force -Path $appDir, $toolsDir | Out-Null
Copy-Item (Join-Path $publish '*') $appDir -Recurse -Force
Copy-Item $patchSrc  $toolsDir -Force
if (Test-Path $verifySrc) { Copy-Item $verifySrc $toolsDir -Force }
Copy-Item $cableSrc $toolsDir -Force
Ok "Instalado em $installDir"

# --- 4. Remove restos do driver antigo (best-effort) ---------------------
Step 'Removendo o driver antigo (se existir)'
$svc = & sc.exe query MacKeyFilter 2>&1 | Out-String
if ($svc -notmatch '1060') {
    try {
        # tira o filtro das colecoes de teclado presentes
        $pats = @('*VID&0001004C_PID&0321&COL01*', '*VID_05AC&PID_0321*COL01*')
        Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object {
            $id = $_.InstanceId; ($pats | Where-Object { $id -like $_ }).Count -gt 0
        } | ForEach-Object {
            $kp = "HKLM:\SYSTEM\CurrentControlSet\Enum\$($_.InstanceId)"
            $cur = (Get-ItemProperty $kp -Name LowerFilters -ErrorAction SilentlyContinue).LowerFilters
            if ($cur -contains 'MacKeyFilter') {
                $novo = @(@($cur) | Where-Object { $_ -and $_ -ne 'MacKeyFilter' })
                if ($novo.Count) { New-ItemProperty $kp -Name LowerFilters -PropertyType MultiString -Value ([string[]]$novo) -Force | Out-Null }
                else { Remove-ItemProperty $kp -Name LowerFilters -ErrorAction SilentlyContinue }
                & "$env:SystemRoot\System32\pnputil.exe" /restart-device "$($_.InstanceId)" 2>&1 | Out-Null
            }
        }
        & sc.exe stop MacKeyFilter  2>&1 | Out-Null
        & sc.exe delete MacKeyFilter 2>&1 | Out-Null
        $sys = Join-Path $env:SystemRoot 'System32\drivers\MacKeyFilter.sys'
        if (Test-Path $sys) { Remove-Item $sys -Force -ErrorAction SilentlyContinue }
        Ok 'Driver antigo removido'
    } catch { Warn "Nao consegui remover tudo do driver antigo: $_" }
} else {
    Ok 'Nenhum driver antigo (ok)'
}

# --- 5. Aplica o patch do descritor nos teclados pareados ----------------
Step 'Ajustando o teclado (fn->F24, Lock->F23)'
try {
    & (Join-Path $toolsDir 'patch-fn-lock.ps1') -NoPause
    Ok 'Patch aplicado (ou ja estava)'
} catch { Warn "Patch nao aplicado agora: $_  (sera reaplicado quando o teclado conectar)" }

# --- 6. Registra a tarefa de auto-reaplicacao (SYSTEM, sob demanda) ------
Step 'Registrando a auto-deteccao de teclados Apple'
& $regTask -ScriptPath (Join-Path $toolsDir 'patch-fn-lock.ps1')
Ok 'Tarefa registrada'

# --- 7. Cabo so carrega (fn tambem com o cabo ligado) --------------------
if (-not $KeepUsb -and -not $Update) {
    Step 'Ligando "cabo so carrega" (fn funciona enquanto carrega)'
    try {
        & (Join-Path $toolsDir 'cable-charge-only.ps1') -Enable -Quiet
        Ok 'Ligado. Desligue no app se quiser usar o teclado pelo cabo.'
    } catch { Warn "Nao consegui ligar o modo cabo: $_" }
}

# --- 8. Atalho no Menu Iniciar -------------------------------------------
Step 'Criando atalho'
try {
    $sh = New-Object -ComObject WScript.Shell
    $lnk = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'MacKeyMapper.lnk'
    $s = $sh.CreateShortcut($lnk)
    $s.TargetPath = $exe
    $s.WorkingDirectory = $appDir
    $s.Description = 'MacKeyMapper (modo sem driver)'
    $s.Save()
    Ok 'Atalho criado no Menu Iniciar'
} catch { Warn "Nao consegui criar o atalho: $_" }

# --- 9. Abre o app (como usuario, nao elevado) ---------------------------
if (-not $NoLaunch) {
    Step 'Abrindo o MacKeyMapper'
    # explorer inicia o processo como o usuario logado (sem herdar a elevacao).
    Start-Process explorer.exe $exe
    Ok 'App iniciado'
}

Write-Host ""
Write-Host "Instalacao concluida (modo sem driver, Secure Boot pode ficar ligado)." -ForegroundColor Green
Write-Host "Confira o estado com: tools\verify-nodriver.ps1" -ForegroundColor Cyan
