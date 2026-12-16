param(
    [Parameter(Mandatory = $true)][string]$AssetDbRoot,
    [Parameter(Mandatory = $true)][string]$BuildRoot
)
$ErrorActionPreference = 'Stop'
$AssetDbRoot = (Resolve-Path -LiteralPath $AssetDbRoot).Path
$BuildRoot = [IO.Path]::GetFullPath($BuildRoot)
New-Item -ItemType Directory -Path $BuildRoot -Force | Out-Null
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$output = Join-Path $BuildRoot 'LosBuilderChecks.exe'
$sources = @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'LosBuilder/Generation') -Filter '*.cs' | ForEach-Object FullName)
$sources += @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'LosBuilder/Vendor/Niflib') -Filter '*.cs' | ForEach-Object FullName)
$sources += Join-Path $PSScriptRoot 'LosBuilderChecks.cs'
& $compiler /nologo /warnaserror+ /target:exe /platform:x64 "/out:$output" `
    /reference:System.Numerics.dll /reference:System.Xml.dll /reference:System.Core.dll `
    /reference:Microsoft.CSharp.dll $sources
if ($LASTEXITCODE -ne 0) { throw 'LOS generator check compilation failed.' }
& $output $AssetDbRoot (Join-Path $BuildRoot 'scratch')
if ($LASTEXITCODE -ne 0) { throw 'LOS generator checks failed.' }
