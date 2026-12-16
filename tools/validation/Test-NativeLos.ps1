# Probes the committed WorldServer/WarZone64.dll against the deployed LOS files the server loads:
# synthetic edge cases (first-query load, empty collision, absent holemap/water, unload), then
# blocked rays through sampled fixture triangles and terrain/water height probes in real zones.
# Zone 160 is excluded because its prebuilt file stores fixture 16 as two separate triangle
# runs, so the native fixture count legitimately differs from the file's declared count.
param(
    [string]$LosRoot = (Join-Path $PSScriptRoot '../../bin/Release/los'),
    [string]$Dll = (Join-Path $PSScriptRoot '../../WorldServer/WarZone64.dll'),
    [int[]]$Zone = @(1, 26, 60, 201, 280, 412)
)
$ErrorActionPreference = 'Stop'
$LosRoot = (Resolve-Path -LiteralPath $LosRoot).Path
$Dll = (Resolve-Path -LiteralPath $Dll).Path
$work = Join-Path ([IO.Path]::GetTempPath()) ('ProjectWAR-NativeLos-' + [Guid]::NewGuid().ToString('N'))
try {
    $zoneArgs = foreach ($id in $Zone) { '--zone'; "$id" }
    & py -3 -I (Join-Path $PSScriptRoot 'verify_native_los.py') --dll $Dll --los-root $LosRoot `
        --scratch-root (Join-Path $work 'scratch') @zoneArgs --output (Join-Path $work 'runtime.json')
    if ($LASTEXITCODE -ne 0) { throw 'Native LOS runtime checks failed.' }
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
