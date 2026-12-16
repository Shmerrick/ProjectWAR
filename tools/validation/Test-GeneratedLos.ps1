# Generates Bastion Stair (zones 160-169) and Mount Gunbad's main zone (60) from the extracted
# client with the built LosBuilder.exe, then runs the strict structural verifier over the
# output and probes it through the committed WarZone64.dll. These zones exercise the fixture
# orientation, collision selection and door surfaces that docs/los/README.md describes, and
# zone 160's generated file is held to the native fixture count the prebuilt file fails.
param(
    [string]$InputRoot = 'C:/Users/Admin/Downloads/myps',
    [string]$Generator = (Join-Path $PSScriptRoot '../../bin/Release/LosBuilder.exe'),
    [string]$Dll = (Join-Path $PSScriptRoot '../../WorldServer/WarZone64.dll'),
    [int[]]$Zone = @(60, 160, 161, 162, 163, 164, 165, 166, 167, 168, 169)
)
$ErrorActionPreference = 'Stop'
$InputRoot = (Resolve-Path -LiteralPath $InputRoot).Path
$Generator = (Resolve-Path -LiteralPath $Generator).Path
$Dll = (Resolve-Path -LiteralPath $Dll).Path
$work = Join-Path ([IO.Path]::GetTempPath()) ('ProjectWAR-GeneratedLos-' + [Guid]::NewGuid().ToString('N'))
try {
    $output = Join-Path $work 'los'
    $zoneArgs = foreach ($id in $Zone) { '--zone'; "$id" }
    & $Generator generate --input-root $InputRoot --output-root $output @zoneArgs | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "LOS generation failed for the requested zones (exit $LASTEXITCODE)." }
    & py -3 -I (Join-Path $PSScriptRoot 'verify_native_los.py') --dll $Dll --los-root $output `
        --scratch-root (Join-Path $work 'scratch') --validate-all @zoneArgs --output (Join-Path $work 'runtime.json') | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Generated LOS failed structural or native checks.' }
    Write-Output ("PASS: generated and verified " + $Zone.Count + " zones.")
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
