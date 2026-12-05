# Compila o Setup.exe (launcher do instalador) com o csc do .NET Framework 4.x,
# que já vem no Windows. Saída: publish\Setup.exe
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'csc.exe do .NET Framework 4 nao encontrado.' }

# Versao vem do Directory.Build.props (ex.: 2.1.0 -> 2.1.0.0)
[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$ver = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
$ver4 = "$ver.0"

$src = Join-Path $root 'setup\SetupLauncher.cs'
$tmp = Join-Path $env:TEMP "mkm-setup-$([guid]::NewGuid().ToString('N')).cs"
(Get-Content $src -Raw -Encoding UTF8) -replace 'public const string Version = "[^"]*"', "public const string Version = `"$ver4`"" |
    Set-Content $tmp -Encoding UTF8
$manifest = Join-Path $root 'setup\Setup.manifest'
$icon = Join-Path $root 'MacKeyMapper.UI\Assets\MacKeyMapper.ico'
$out = Join-Path $root 'publish\Setup.exe'
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null

& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$out" "/win32manifest:$manifest" "/win32icon:$icon" `
    /r:System.Windows.Forms.dll $tmp
$code = $LASTEXITCODE
Remove-Item $tmp -Force -ErrorAction SilentlyContinue
if ($code -ne 0) { throw "csc falhou ($code)" }
Write-Host "Setup.exe $ver4 -> $out" -ForegroundColor Green
