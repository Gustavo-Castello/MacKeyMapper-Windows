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
    [switch]$Update,
    [switch]$Gui,         # janela de progresso em vez do console (Setup.exe e atualizacao pelo app)
    [string]$RenderPreview # (dev) salva um PNG da janela de progresso e sai, sem instalar nada
)

$ErrorActionPreference = 'Stop'
if ($RenderPreview) { $Gui = [switch]::new($true) }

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
    $f.Text = $(if ($Update) { 'Atualizando o MacKeyMapper' } else { 'Instalando o MacKeyMapper' })
    $f.ClientSize = New-Object System.Drawing.Size(440, 190)
    $f.FormBorderStyle = 'FixedDialog'; $f.MaximizeBox = $false; $f.MinimizeBox = $false
    $f.StartPosition = 'CenterScreen'; $f.TopMost = $true
    $f.BackColor = [System.Drawing.Color]::White
    $f.Font = New-Object System.Drawing.Font('Segoe UI', 9.5)
    $exeIcon = Join-Path $PSScriptRoot '..\publish\win-x64\MacKeyMapper.UI.exe'
    try { if (Test-Path $exeIcon) { $f.Icon = [System.Drawing.Icon]::ExtractAssociatedIcon((Resolve-Path $exeIcon).Path) } } catch { }

    $title = New-Object System.Windows.Forms.Label
    $title.Text = 'MacKeyMapper'; $title.Font = New-Object System.Drawing.Font('Segoe UI Semibold', 14)
    $title.AutoSize = $true; $title.Location = New-Object System.Drawing.Point(22, 16)
    $f.Controls.Add($title)

    $script:lbl = New-Object System.Windows.Forms.Label
    $lbl.Text = 'Preparando...'; $lbl.AutoSize = $false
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
    $btn.Text = 'Concluir'; $btn.Size = New-Object System.Drawing.Size(96, 30)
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
    if ($script:warnings.Count) { $text += "`nAvisos: " + ($script:warnings -join ' | ') }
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
    Step 'Copiando os arquivos…'
    $script:bar.Value = 4
    $done = $RenderPreview -replace '\.png$', '-done.png'
    $bmp = New-Object System.Drawing.Bitmap $script:form.Width, $script:form.Height
    $script:form.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle 0, 0, $bmp.Width, $bmp.Height)); $bmp.Save($RenderPreview)
    $script:bar.Value = $script:bar.Maximum
    $script:lbl.Text = 'Pronto! O MacKeyMapper está na bandeja, perto do relógio. Se o cabo do teclado estiver conectado, desconecte e conecte de novo.'
    $script:btn.Visible = $true; Pump
    $script:form.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle 0, 0, $bmp.Width, $bmp.Height)); $bmp.Save($done)
    $script:form.Close(); exit 0
}

trap {
    if ($script:form) { Finish ("Não foi possível concluir: " + $_.Exception.Message) $true; exit 1 }
    break
}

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
Step 'Fechando o MacKeyMapper (se estiver aberto)…'
Get-Process 'MacKeyMapper.UI' -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 800
Ok 'Pronto'

# --- 3. Copia app + ferramentas ------------------------------------------
Step 'Copiando os arquivos…'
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
Ok "Instalado em $installDir"

# Registra em Configurações > Aplicativos instalados (desinstalar por lá)
try {
    $ver = '0.0.0'
    try { $ver = (Get-Item $exe).VersionInfo.ProductVersion -replace '\+.*$', '' } catch { }
    $arp = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\MacKeyMapper'
    New-Item $arp -Force | Out-Null
    $vals = @{
        DisplayName     = 'MacKeyMapper'
        DisplayVersion  = $ver
        Publisher       = 'NerdWork'
        DisplayIcon     = "$exe,0"
        InstallLocation = $installDir
        URLInfoAbout    = 'https://github.com/Gustavo-Castello/MacKeyMapper-Windows'
        HelpLink        = 'https://github.com/Gustavo-Castello/MacKeyMapper-Windows'
        UninstallString = "`"$(Join-Path $installDir 'Setup.exe')`" /uninstall"
        QuietUninstallString = "`"$(Join-Path $installDir 'Setup.exe')`" /uninstall /quiet"
    }
    foreach ($k in $vals.Keys) { New-ItemProperty $arp -Name $k -Value $vals[$k] -PropertyType String -Force | Out-Null }
    New-ItemProperty $arp -Name NoModify -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty $arp -Name NoRepair -Value 1 -PropertyType DWord -Force | Out-Null
    $kb = [int]((Get-ChildItem $installDir -Recurse -File | Measure-Object Length -Sum).Sum / 1KB)
    New-ItemProperty $arp -Name EstimatedSize -Value $kb -PropertyType DWord -Force | Out-Null
} catch { Warn "Nao consegui registrar em Aplicativos instalados: $_" }

# --- 4. Remove restos do driver antigo (best-effort) ---------------------
Step 'Conferindo versões antigas…'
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
Step 'Ajustando a tecla fn do teclado Apple…'
try {
    & (Join-Path $toolsDir 'patch-fn-lock.ps1') -NoPause
    Ok 'Patch aplicado (ou ja estava)'
} catch { Warn "Patch nao aplicado agora: $_  (sera reaplicado quando o teclado conectar)" }

# --- 6. Registra a tarefa de auto-reaplicacao (SYSTEM, sob demanda) ------
Step 'Preparando a detecção de teclados Apple…'
& $regTask -ScriptPath (Join-Path $toolsDir 'patch-fn-lock.ps1')
Ok 'Tarefa registrada'

# --- 7. Cabo so carrega (fn tambem com o cabo ligado) --------------------
if (-not $KeepUsb -and -not $Update) {
    Step 'Ligando o modo "cabo só carrega"…'
    try {
        & (Join-Path $toolsDir 'cable-charge-only.ps1') -Enable -Quiet
        Ok 'Ligado. Desligue no app se quiser usar o teclado pelo cabo.'
    } catch { Warn "Nao consegui ligar o modo cabo: $_" }
}

# --- 8. Atalho no Menu Iniciar -------------------------------------------
Step 'Criando o atalho no Menu Iniciar…'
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
    Step 'Abrindo o MacKeyMapper…'
    # explorer inicia o processo como o usuario logado (sem herdar a elevacao).
    Start-Process explorer.exe $exe
    Ok 'App iniciado'
}

if ($script:form) {
    if ($Update) {
        Finish 'Atualização concluída. O MacKeyMapper já está aberto na bandeja.' $false 4000
    } else {
        $msg = 'Pronto! O MacKeyMapper está na bandeja, perto do relógio.'
        if (-not $KeepUsb) { $msg += ' Se o cabo do teclado estiver conectado, desconecte e conecte de novo.' }
        Finish $msg
    }
} else {
    Write-Host ""
    Write-Host "Instalacao concluida (modo sem driver, Secure Boot pode ficar ligado)." -ForegroundColor Green
    Write-Host "Confira o estado com: tools\verify-nodriver.ps1" -ForegroundColor Cyan
}
