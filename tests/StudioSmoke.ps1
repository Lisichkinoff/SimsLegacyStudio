param([string] $OutputPath = [IO.Path]::Combine([IO.Path]::GetTempPath(), [Guid]::NewGuid().ToString('N').Substring(0, 10)))
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$destination = [IO.Directory]::CreateDirectory($OutputPath).FullName
$sources = Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }
$portraits = Get-ChildItem -LiteralPath (Join-Path $root 'assets') -Filter 'portrait-*.jpg' |
    ForEach-Object { '/resource:{0},{1}' -f $_.FullName, $_.Name }
$runner = Join-Path $destination 'StudioSmoke.exe'
& $compiler /nologo /target:exe /main:SimsLegacy.StudioSmoke /codepage:65001 "/out:$runner" /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.IO.Compression.dll $portraits $sources (Join-Path $PSScriptRoot 'StudioSmoke.cs') (Join-Path $PSScriptRoot 'ModsSmoke.cs') (Join-Path $PSScriptRoot 'ExpansionSmoke.cs')
if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
& $runner $destination
if ($LASTEXITCODE -ne 0) { throw 'Studio test failed.' }
Write-Output $destination
