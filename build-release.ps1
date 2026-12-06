# Gera uma versão autônoma single-file do NerdKeys.
# Uso:  ./build-release.ps1            (win-x64)
#       ./build-release.ps1 -Rid win-arm64

param(
    [string]$Rid = "win-x64",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$outDir = Join-Path $root "publish/$Rid"

Write-Host "Publicando NerdKeys para $Rid ($Configuration)..." -ForegroundColor Cyan

dotnet publish (Join-Path $root "NerdKeys.UI/NerdKeys.UI.csproj") `
    -c $Configuration `
    -r $Rid `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o $outDir

if ($LASTEXITCODE -ne 0) {
    throw "Falha na publicação (código $LASTEXITCODE)."
}

Write-Host ""
Write-Host "Pronto! Executável em:" -ForegroundColor Green
Write-Host "  $outDir\NerdKeys.exe" -ForegroundColor Green
