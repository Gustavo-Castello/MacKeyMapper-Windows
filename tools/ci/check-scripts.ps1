# Confere a sintaxe de todos os scripts PowerShell do instalador e das ferramentas
# (no Windows PowerShell 5.1, que é quem roda o instalador nos PCs dos usuários).
# Uso: powershell -NoProfile -File tools\ci\check-scripts.ps1
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$bad = 0
Get-ChildItem $root -Recurse -Filter *.ps1 |
    Where-Object { $_.FullName -notmatch '[\\/](bin|obj|publish|dist)[\\/]' } |
    ForEach-Object {
        $tokens = $null; $errors = $null
        [System.Management.Automation.Language.Parser]::ParseFile($_.FullName, [ref]$tokens, [ref]$errors) | Out-Null
        $rel = $_.FullName.Substring($root.Path.Length + 1)
        if ($errors.Count -gt 0) {
            $bad++
            foreach ($e in $errors) { Write-Host "FAIL: $rel ($($e.Extent.StartLineNumber)): $($e.Message)" }
        } else {
            Write-Host "PASS: $rel"
        }
    }
if ($bad -gt 0) { throw "$bad script(s) with syntax errors." }
