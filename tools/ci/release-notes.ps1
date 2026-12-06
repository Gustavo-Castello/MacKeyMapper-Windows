# Monta as notas da release a partir do CHANGELOG.md (seção da versão) e do rodapé
# padrão em .github/release-footer.md. Uso: tools\ci\release-notes.ps1 -Version 2.2.0 -Out notes.md
param(
    [Parameter(Mandatory)] [string]$Version,
    [Parameter(Mandatory)] [string]$Out
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$lines = Get-Content (Join-Path $root 'CHANGELOG.md') -Encoding UTF8
$start = -1
for ($i = 0; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match "^## \[$([regex]::Escape($Version))\]") { $start = $i + 1; break }
}
if ($start -lt 0) { throw "CHANGELOG.md has no ## [$Version] section." }
$section = New-Object System.Collections.Generic.List[string]
for ($i = $start; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match '^## \[' -or $lines[$i] -match '^\[[^\]]+\]:\s') { break }
    $section.Add($lines[$i])
}
$body = ($section -join "`n").Trim()
if (-not $body) { throw "The ## [$Version] section of CHANGELOG.md is empty." }
$footer = Get-Content (Join-Path $root '.github\release-footer.md') -Raw -Encoding UTF8
$text = $body + "`n`n" + $footer.Trim() + "`n"
[System.IO.File]::WriteAllText($Out, $text, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "Release notes for $Version written to $Out"
