#requires -Version 5.1
<#
  Install-NoDriver.ps1 - instalador do NerdKeys no MODO SEM DRIVER.

  NAO instala driver de kernel, NAO pede para desligar o Secure Boot nem ligar o
  modo teste. Em vez disso:
    1. (opcional) compila o app em single-file;
    2. copia o app para "Program Files\NerdKeys\app";
    3. copia as ferramentas (patch do descritor) para "...\NerdKeys\tools";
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

  Os textos seguem o idioma do Windows (pt, en ou es; outros caem em ingles).
#>
param(
    [switch]$SkipBuild,
    [switch]$NoLaunch,
    [switch]$KeepUsb,
    [switch]$Update,
    [switch]$Gui,         # janela de progresso em vez do console (Setup.exe e atualizacao pelo app)
    [string]$RenderPreview, # (dev) salva um PNG da janela de progresso e sai, sem instalar nada
    [string]$Lang           # (dev) forca pt, en ou es nos textos
)

$ErrorActionPreference = 'Stop'
if ($RenderPreview) { $Gui = [switch]::new($true) }

# --- Textos (pt / en / es) ------------------------------------------------
$script:Lang = if ($Lang) { $Lang } else { (Get-UICulture).TwoLetterISOLanguageName }
$script:Strings = @{
    en = @{
        'title.install'  = 'Installing NerdKeys'
        'title.update'   = 'Updating NerdKeys'
        'prep'           = 'Preparing...'
        's.build'        = 'Building the app (single file)'
        'ok.built'       = 'Built'
        'err.build'      = 'Build failed (build-release.ps1 returned {0}).'
        'err.notfound'   = 'Could not find the built app in {0}. Run without -SkipBuild.'
        's.close'        = 'Closing NerdKeys (if it is open)...'
        'ok.ready'       = 'Ready'
        's.copy'         = 'Copying files...'
        'ok.installedAt' = 'Installed to {0}'
        'warn.arp'       = 'Could not register in Installed apps: {0}'
        's.old'          = 'Checking older versions...'
        'ok.oldRemoved'  = 'Old driver removed'
        'warn.oldRemove' = 'Could not remove everything from the old driver: {0}'
        'ok.noOld'       = 'No old driver (ok)'
        's.fn'           = 'Adjusting the fn key of the Apple keyboard...'
        'ok.patch'       = 'Adjustment applied (or already in place)'
        'warn.patch'     = 'Adjustment not applied right now: {0} (it will be applied again when the keyboard connects)'
        's.task'         = 'Preparing Apple keyboard detection...'
        'ok.task'        = 'Task registered'
        's.cable'        = 'Turning on the "charge-only cable" mode...'
        'ok.cable'       = 'On. Turn it off in the app if you want to use the keyboard over the cable.'
        'warn.cable'     = 'Could not turn on the cable mode: {0}'
        's.shortcut'     = 'Creating the Start menu shortcut...'
        'ok.shortcut'    = 'Start menu shortcut created'
        'warn.shortcut'  = 'Could not create the shortcut: {0}'
        'warn.legacy'    = 'Could not fully remove the old MacKeyMapper install: {0}'
        's.launch'       = 'Opening NerdKeys...'
        'ok.launch'      = 'App started'
        'fin.update'     = 'Update complete. NerdKeys is already open in the tray.'
        'fin.install'    = 'Done! NerdKeys is in the tray, near the clock.'
        'fin.cable'      = 'If the keyboard cable is plugged in, unplug it and plug it back in.'
        'fin.fail'       = 'Could not finish: {0}'
        'warnings'       = 'Warnings: '
        'btn.close'      = 'Close'
        'con.done'       = 'Installation complete (no-driver mode, Secure Boot can stay on).'
        'con.verify'     = 'Check the status with: tools\verify-nodriver.ps1'
    }
    pt = @{
        'title.install'  = 'Instalando o NerdKeys'
        'title.update'   = 'Atualizando o NerdKeys'
        'prep'           = 'Preparando...'
        's.build'        = 'Compilando o app (arquivo único)'
        'ok.built'       = 'Compilado'
        'err.build'      = 'Falha ao compilar (build-release.ps1 retornou {0}).'
        'err.notfound'   = 'Não encontrei o app compilado em {0}. Rode sem -SkipBuild.'
        's.close'        = 'Fechando o NerdKeys (se estiver aberto)...'
        'ok.ready'       = 'Pronto'
        's.copy'         = 'Copiando os arquivos...'
        'ok.installedAt' = 'Instalado em {0}'
        'warn.arp'       = 'Não consegui registrar em Aplicativos instalados: {0}'
        's.old'          = 'Conferindo versões antigas...'
        'ok.oldRemoved'  = 'Driver antigo removido'
        'warn.oldRemove' = 'Não consegui remover tudo do driver antigo: {0}'
        'ok.noOld'       = 'Nenhum driver antigo (ok)'
        's.fn'           = 'Ajustando a tecla fn do teclado Apple...'
        'ok.patch'       = 'Ajuste aplicado (ou já estava)'
        'warn.patch'     = 'Ajuste não aplicado agora: {0} (será reaplicado quando o teclado conectar)'
        's.task'         = 'Preparando a detecção de teclados Apple...'
        'ok.task'        = 'Tarefa registrada'
        's.cable'        = 'Ligando o modo "cabo só carrega"...'
        'ok.cable'       = 'Ligado. Desligue no app se quiser usar o teclado pelo cabo.'
        'warn.cable'     = 'Não consegui ligar o modo cabo: {0}'
        's.shortcut'     = 'Criando o atalho no Menu Iniciar...'
        'ok.shortcut'    = 'Atalho criado no Menu Iniciar'
        'warn.shortcut'  = 'Não consegui criar o atalho: {0}'
        'warn.legacy'    = 'Não consegui remover toda a instalação antiga do MacKeyMapper: {0}'
        's.launch'       = 'Abrindo o NerdKeys...'
        'ok.launch'      = 'App iniciado'
        'fin.update'     = 'Atualização concluída. O NerdKeys já está aberto na bandeja.'
        'fin.install'    = 'Pronto! O NerdKeys está na bandeja, perto do relógio.'
        'fin.cable'      = 'Se o cabo do teclado estiver conectado, desconecte e conecte de novo.'
        'fin.fail'       = 'Não foi possível concluir: {0}'
        'warnings'       = 'Avisos: '
        'btn.close'      = 'Concluir'
        'con.done'       = 'Instalação concluída (modo sem driver, Secure Boot pode ficar ligado).'
        'con.verify'     = 'Confira o estado com: tools\verify-nodriver.ps1'
    }
    es = @{
        'title.install'  = 'Instalando NerdKeys'
        'title.update'   = 'Actualizando NerdKeys'
        'prep'           = 'Preparando...'
        's.build'        = 'Compilando la app (archivo único)'
        'ok.built'       = 'Compilado'
        'err.build'      = 'Falló la compilación (build-release.ps1 devolvió {0}).'
        'err.notfound'   = 'No encontré la app compilada en {0}. Ejecuta sin -SkipBuild.'
        's.close'        = 'Cerrando NerdKeys (si está abierto)...'
        'ok.ready'       = 'Listo'
        's.copy'         = 'Copiando archivos...'
        'ok.installedAt' = 'Instalado en {0}'
        'warn.arp'       = 'No pude registrar en Aplicaciones instaladas: {0}'
        's.old'          = 'Revisando versiones anteriores...'
        'ok.oldRemoved'  = 'Controlador antiguo eliminado'
        'warn.oldRemove' = 'No pude eliminar todo del controlador antiguo: {0}'
        'ok.noOld'       = 'No hay controlador antiguo (ok)'
        's.fn'           = 'Ajustando la tecla fn del teclado Apple...'
        'ok.patch'       = 'Ajuste aplicado (o ya estaba)'
        'warn.patch'     = 'Ajuste no aplicado por ahora: {0} (se volverá a aplicar cuando el teclado se conecte)'
        's.task'         = 'Preparando la detección de teclados Apple...'
        'ok.task'        = 'Tarea registrada'
        's.cable'        = 'Activando el modo "cable solo carga"...'
        'ok.cable'       = 'Activado. Desactívalo en la app si quieres usar el teclado por cable.'
        'warn.cable'     = 'No pude activar el modo cable: {0}'
        's.shortcut'     = 'Creando el acceso directo en el menú Inicio...'
        'ok.shortcut'    = 'Acceso directo creado en el menú Inicio'
        'warn.shortcut'  = 'No pude crear el acceso directo: {0}'
        'warn.legacy'    = 'No pude quitar del todo la instalación antigua de MacKeyMapper: {0}'
        's.launch'       = 'Abriendo NerdKeys...'
        'ok.launch'      = 'App iniciada'
        'fin.update'     = 'Actualización completada. NerdKeys ya está abierto en la bandeja.'
        'fin.install'    = '¡Listo! NerdKeys está en la bandeja, junto al reloj.'
        'fin.cable'      = 'Si el cable del teclado está conectado, desconéctalo y vuelve a conectarlo.'
        'fin.fail'       = 'No se pudo completar: {0}'
        'warnings'       = 'Avisos: '
        'btn.close'      = 'Cerrar'
        'con.done'       = 'Instalación completada (modo sin controlador, Secure Boot puede quedar activado).'
        'con.verify'     = 'Revisa el estado con: tools\verify-nodriver.ps1'
    }
}
function L([string]$k, [object[]]$a = @()) {
    $pack = $script:Strings[$script:Lang]
    if (-not $pack) { $pack = $script:Strings.en }
    $t = $pack[$k]
    if ($null -eq $t) { $t = $script:Strings.en[$k] }
    if ($a.Count) { return ($t -f $a) }
    return $t
}

# --- Elevacao -------------------------------------------------------------
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin -and -not $RenderPreview) {
    $a = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    if ($SkipBuild) { $a += ' -SkipBuild' }
    if ($NoLaunch)  { $a += ' -NoLaunch' }
    if ($KeepUsb)   { $a += ' -KeepUsb' }
    if ($Update)    { $a += ' -Update' }
    if ($Gui)       { $a = '-WindowStyle Hidden ' + $a + ' -Gui' }
    Start-Process powershell.exe -Verb RunAs -ArgumentList $a -WindowStyle ($(if ($Gui) { 'Hidden' } else { 'Normal' }))
    exit
}

# --- Saida: console ou janela de progresso --------------------------------
$script:warnings = @()
$script:stepNo = 0
$script:totalSteps = 9
$script:form = $null

if ($Gui) {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    [System.Windows.Forms.Application]::EnableVisualStyles()
    $f = New-Object System.Windows.Forms.Form
    $f.Text = $(if ($Update) { L 'title.update' } else { L 'title.install' })
    $f.ClientSize = New-Object System.Drawing.Size(440, 190)
    $f.FormBorderStyle = 'FixedDialog'; $f.MaximizeBox = $false; $f.MinimizeBox = $false
    $f.StartPosition = 'CenterScreen'; $f.TopMost = $true
    $f.BackColor = [System.Drawing.Color]::White
    $f.Font = New-Object System.Drawing.Font('Segoe UI', 9.5)
    $exeIcon = Join-Path $PSScriptRoot '..\publish\win-x64\NerdKeys.exe'
    try { if (Test-Path $exeIcon) { $f.Icon = [System.Drawing.Icon]::ExtractAssociatedIcon((Resolve-Path $exeIcon).Path) } } catch { }

    $title = New-Object System.Windows.Forms.Label
    $title.Text = 'NerdKeys'; $title.Font = New-Object System.Drawing.Font('Segoe UI Semibold', 14)
    $title.AutoSize = $true; $title.Location = New-Object System.Drawing.Point(22, 16)
    $f.Controls.Add($title)

    $script:lbl = New-Object System.Windows.Forms.Label
    $lbl.Text = L 'prep'; $lbl.AutoSize = $false
    $lbl.Size = New-Object System.Drawing.Size(396, 40); $lbl.Location = New-Object System.Drawing.Point(24, 56)
    $lbl.ForeColor = [System.Drawing.Color]::FromArgb(55, 65, 81)
    $f.Controls.Add($lbl)

    $script:bar = New-Object System.Windows.Forms.ProgressBar
    $bar.Location = New-Object System.Drawing.Point(24, 100); $bar.Size = New-Object System.Drawing.Size(392, 14)
    $bar.Maximum = $script:totalSteps
    $f.Controls.Add($bar)

    $nerd = New-Object System.Windows.Forms.Label
    $nerd.Text = 'Powered by NerdWork'; $nerd.AutoSize = $true
    $nerd.ForeColor = [System.Drawing.Color]::FromArgb(107, 114, 128)
    $nerd.Location = New-Object System.Drawing.Point(22, 152)
    $f.Controls.Add($nerd)

    $script:btn = New-Object System.Windows.Forms.Button
    $btn.Text = L 'btn.close'; $btn.Size = New-Object System.Drawing.Size(96, 30)
    $btn.Location = New-Object System.Drawing.Point(320, 146); $btn.Visible = $false
    $btn.Add_Click({ $script:form.Close() })
    $f.Controls.Add($btn)
    $f.AcceptButton = $btn

    $script:form = $f
    if ($RenderPreview) { $f.StartPosition = 'Manual'; $f.Location = New-Object System.Drawing.Point(-3000, -3000); $f.ShowInTaskbar = $false }
    $f.Show()
    [System.Windows.Forms.Application]::DoEvents()
}

function Pump { if ($script:form) { [System.Windows.Forms.Application]::DoEvents() } }
function Step($t) {
    $script:stepNo++
    if ($script:form) {
        $script:lbl.Text = $t
        $script:bar.Value = [Math]::Min($script:stepNo, $script:bar.Maximum)
        Pump
    } else { Write-Host "`n=== $t ===" -ForegroundColor Cyan }
}
function Ok($t)   { if ($script:form) { Pump } else { Write-Host "  [OK] $t" -ForegroundColor Green } }
function Warn($t) { $script:warnings += "$t"; if ($script:form) { Pump } else { Write-Host "  [!]  $t" -ForegroundColor Yellow } }

# Mostra o resultado final na janela e espera o usuario fechar (ou fecha sozinha).
function Finish([string]$msg, [bool]$failed = $false, [int]$autoCloseMs = 0) {
    if (-not $script:form) { return }
    $script:bar.Value = $script:bar.Maximum
    $text = $msg
    if ($script:warnings.Count) { $text += "`n" + (L 'warnings') + ($script:warnings -join ' | ') }
    $script:lbl.Text = $text
    if ($failed) { $script:lbl.ForeColor = [System.Drawing.Color]::FromArgb(185, 28, 28) }
    $script:btn.Visible = $true; $script:btn.Focus() | Out-Null
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($script:form.Visible) {
        [System.Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 50
        if ($autoCloseMs -gt 0 -and -not $failed -and $sw.ElapsedMilliseconds -gt $autoCloseMs) { $script:form.Close() }
    }
}

if ($RenderPreview) {
    Step (L 's.copy')
    $script:bar.Value = 4
    $done = $RenderPreview -replace '\.png$', '-done.png'
    $bmp = New-Object System.Drawing.Bitmap $script:form.Width, $script:form.Height
    $script:form.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle 0, 0, $bmp.Width, $bmp.Height)); $bmp.Save($RenderPreview)
    $script:bar.Value = $script:bar.Maximum
    $script:lbl.Text = (L 'fin.install') + ' ' + (L 'fin.cable')
    $script:btn.Visible = $true; Pump
    $script:form.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle 0, 0, $bmp.Width, $bmp.Height)); $bmp.Save($done)
    $script:form.Close(); exit 0
}

trap {
    if ($script:form) { Finish (L 'fin.fail' @($_.Exception.Message)) $true; exit 1 }
    break
}

$repo       = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$installDir = Join-Path $env:ProgramFiles 'NerdKeys'
$appDir     = Join-Path $installDir 'app'
$toolsDir   = Join-Path $installDir 'tools'
$exe        = Join-Path $appDir 'NerdKeys.exe'
$patchSrc   = Join-Path $repo 'tools\hid-probe\patch-fn-lock.ps1'
$verifySrc  = Join-Path $repo 'tools\verify-nodriver.ps1'
$regTask    = Join-Path $repo 'installer\register-autopatch.ps1'
$cableSrc   = Join-Path $repo 'installer\cable-charge-only.ps1'

# --- 1. Compila (single-file) --------------------------------------------
$publish = Join-Path $repo 'publish\win-x64'
if (-not $SkipBuild) {
    Step (L 's.build')
    & (Join-Path $repo 'build-release.ps1') | Out-Null
    if ($LASTEXITCODE -ne 0) { throw (L 'err.build' @($LASTEXITCODE)) }
    Ok (L 'ok.built')
}
if (-not (Test-Path (Join-Path $publish 'NerdKeys.exe'))) {
    throw (L 'err.notfound' @($publish))
}

# --- 2. Encerra instancias em execucao -----------------------------------
Step (L 's.close')
Get-Process 'NerdKeys', 'MacKeyMapper.UI' -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 800
Ok (L 'ok.ready')

# Vindo do MacKeyMapper (ate a 2.3.1): tira a instalacao com o nome antigo. Os ajustes
# (%APPDATA%\MacKeyMapper) ficam, e o app copia para %APPDATA%\NerdKeys ao abrir.
$legacyDir = Join-Path $env:ProgramFiles 'MacKeyMapper'
$legacyRun = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
try {
    Unregister-ScheduledTask -TaskName 'AutoPatchFn' -TaskPath '\MacKeyMapper\' -Confirm:$false -ErrorAction SilentlyContinue
    try {
        $svcObj = New-Object -ComObject Schedule.Service; $svcObj.Connect()
        $svcObj.GetFolder('\').DeleteFolder('MacKeyMapper', 0)
    } catch { }
    Remove-Item (Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'MacKeyMapper.lnk') -Force -ErrorAction SilentlyContinue
    Remove-Item 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\MacKeyMapper' -Recurse -Force -ErrorAction SilentlyContinue
    if ($null -ne (Get-ItemProperty $legacyRun -Name 'MacKeyMapper' -ErrorAction SilentlyContinue)) {
        New-ItemProperty $legacyRun -Name 'NerdKeys' -Value "`"$exe`"" -PropertyType String -Force | Out-Null
        Remove-ItemProperty $legacyRun -Name 'MacKeyMapper' -ErrorAction SilentlyContinue
    }
    if (Test-Path $legacyDir) { Remove-Item $legacyDir -Recurse -Force -ErrorAction SilentlyContinue }
} catch { Warn (L 'warn.legacy' @($_)) }

# --- 3. Copia app + ferramentas ------------------------------------------
Step (L 's.copy')
New-Item -ItemType Directory -Force -Path $appDir, $toolsDir | Out-Null
Copy-Item (Join-Path $publish '*') $appDir -Recurse -Force
Copy-Item $patchSrc  $toolsDir -Force
if (Test-Path $verifySrc) { Copy-Item $verifySrc $toolsDir -Force }
Copy-Item $cableSrc $toolsDir -Force
# Desinstalador (Setup.exe /uninstall) fica na pasta do app, para "Aplicativos instalados".
$setupSrc = Join-Path $repo 'Setup.exe'
if (-not (Test-Path $setupSrc)) { $setupSrc = Join-Path $repo 'publish\Setup.exe' }
if (Test-Path $setupSrc) { Copy-Item $setupSrc $installDir -Force }
Copy-Item (Join-Path $repo 'installer\Uninstall-NoDriver.ps1') $toolsDir -Force
# Arquivos baixados da internet trazem a "marca da web"; tira para o Windows não
# bloquear/avisar a cada abertura do app instalado.
Get-ChildItem $installDir -Recurse -File | Unblock-File -ErrorAction SilentlyContinue
Ok (L 'ok.installedAt' @($installDir))

# Registra em Configurações > Aplicativos instalados (desinstalar por lá)
try {
    $ver = '0.0.0'
    try { $ver = (Get-Item $exe).VersionInfo.ProductVersion -replace '\+.*$', '' } catch { }
    $arp = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\NerdKeys'
    New-Item $arp -Force | Out-Null
    $vals = @{
        DisplayName     = 'NerdKeys'
        DisplayVersion  = $ver
        Publisher       = 'NerdWork'
        DisplayIcon     = "$exe,0"
        InstallLocation = $installDir
        URLInfoAbout    = 'https://github.com/Gustavo-Castello/NerdKeys'
        HelpLink        = 'https://github.com/Gustavo-Castello/NerdKeys'
        UninstallString = "`"$(Join-Path $installDir 'Setup.exe')`" /uninstall"
        QuietUninstallString = "`"$(Join-Path $installDir 'Setup.exe')`" /uninstall /quiet"
    }
    foreach ($k in $vals.Keys) { New-ItemProperty $arp -Name $k -Value $vals[$k] -PropertyType String -Force | Out-Null }
    New-ItemProperty $arp -Name NoModify -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty $arp -Name NoRepair -Value 1 -PropertyType DWord -Force | Out-Null
    $kb = [int]((Get-ChildItem $installDir -Recurse -File | Measure-Object Length -Sum).Sum / 1KB)
    New-ItemProperty $arp -Name EstimatedSize -Value $kb -PropertyType DWord -Force | Out-Null
} catch { Warn (L 'warn.arp' @($_)) }

# --- 4. Remove restos do driver antigo (best-effort) ---------------------
Step (L 's.old')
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
        Ok (L 'ok.oldRemoved')
    } catch { Warn (L 'warn.oldRemove' @($_)) }
} else {
    Ok (L 'ok.noOld')
}

# --- 5. Aplica o patch do descritor nos teclados pareados ----------------
Step (L 's.fn')
try {
    & (Join-Path $toolsDir 'patch-fn-lock.ps1') -NoPause
    Ok (L 'ok.patch')
} catch { Warn (L 'warn.patch' @($_)) }

# --- 6. Registra a tarefa de auto-reaplicacao (SYSTEM, sob demanda) ------
Step (L 's.task')
& $regTask -ScriptPath (Join-Path $toolsDir 'patch-fn-lock.ps1')
Ok (L 'ok.task')

# --- 7. Cabo so carrega (fn tambem com o cabo ligado) --------------------
if (-not $KeepUsb -and -not $Update) {
    Step (L 's.cable')
    try {
        & (Join-Path $toolsDir 'cable-charge-only.ps1') -Enable -Quiet
        Ok (L 'ok.cable')
    } catch { Warn (L 'warn.cable' @($_)) }
}

# --- 8. Atalho no Menu Iniciar -------------------------------------------
Step (L 's.shortcut')
try {
    $sh = New-Object -ComObject WScript.Shell
    $lnk = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'NerdKeys.lnk'
    $s = $sh.CreateShortcut($lnk)
    $s.TargetPath = $exe
    $s.WorkingDirectory = $appDir
    $s.Description = 'NerdKeys'
    $s.Save()
    Ok (L 'ok.shortcut')
} catch { Warn (L 'warn.shortcut' @($_)) }

# --- 9. Abre o app (como usuario, nao elevado) ---------------------------
if (-not $NoLaunch) {
    Step (L 's.launch')
    # explorer inicia o processo como o usuario logado (sem herdar a elevacao).
    Start-Process explorer.exe $exe
    Ok (L 'ok.launch')
}

if ($script:form) {
    if ($Update) {
        Finish (L 'fin.update') $false 4000
    } else {
        $msg = L 'fin.install'
        if (-not $KeepUsb) { $msg += ' ' + (L 'fin.cable') }
        Finish $msg
    }
} else {
    Write-Host ""
    Write-Host (L 'con.done') -ForegroundColor Green
    Write-Host (L 'con.verify') -ForegroundColor Cyan
}
