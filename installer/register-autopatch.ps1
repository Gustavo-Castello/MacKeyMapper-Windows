#requires -Version 5.1
<#
  register-autopatch.ps1 - registra (ou remove) a tarefa agendada que reaplica o
  patch do descritor HID (fn->F24, Lock->F23) do Magic Keyboard SEM pedir UAC.

  A tarefa roda como SYSTEM, sob demanda (sem gatilho de horário): o app a dispara
  com `schtasks /run` quando detecta um teclado Apple novo/re-pareado sem o patch.
  Assim o usuário aprova o admin UMA vez (no instalador) e nunca mais vê UAC.

  Uso (precisa de admin):
    register-autopatch.ps1 -ScriptPath "C:\Program Files\MacKeyMapper\tools\patch-fn-lock.ps1"
    register-autopatch.ps1 -Unregister
#>
param(
    [string]$ScriptPath,
    [switch]$Unregister,
    [string]$TaskPath = '\MacKeyMapper\',
    [string]$TaskName = 'AutoPatchFn'
)

$ErrorActionPreference = 'Stop'

# --- Elevação -------------------------------------------------------------
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $a = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    if ($ScriptPath) { $a += " -ScriptPath `"$ScriptPath`"" }
    if ($Unregister) { $a += " -Unregister" }
    Start-Process powershell.exe -Verb RunAs -ArgumentList $a
    exit
}

$fullName = ($TaskPath.TrimEnd('\') + '\' + $TaskName)

if ($Unregister) {
    try {
        Unregister-ScheduledTask -TaskName $TaskName -TaskPath $TaskPath -Confirm:$false -ErrorAction Stop
        Write-Host "Tarefa removida: $fullName" -ForegroundColor Green
    } catch {
        Write-Host "Tarefa nao estava registrada ($fullName)." -ForegroundColor Yellow
    }
    return
}

if (-not $ScriptPath) { throw "Informe -ScriptPath (caminho de patch-fn-lock.ps1)." }
if (-not (Test-Path $ScriptPath)) { throw "Script nao encontrado: $ScriptPath" }
$ScriptPath = (Resolve-Path $ScriptPath).Path

$arg = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$ScriptPath`" -NoPause"
$action    = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument $arg
$principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
$settings  = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
                -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Minutes 5)

Register-ScheduledTask -TaskName $TaskName -TaskPath $TaskPath `
    -Action $action -Principal $principal -Settings $settings `
    -Description 'MacKeyMapper: reaplica o ajuste de fn/Lock do Magic Keyboard (sob demanda).' `
    -Force | Out-Null

Write-Host "Tarefa registrada: $fullName (SYSTEM, sob demanda)." -ForegroundColor Green
