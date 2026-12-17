# Checks the LOS data the server will load (bin/Release/los) in two ways.
# 1. When the los-data release is installed in deps/los-generated, every file its SHA256SUMS lists
#    must be in the build output byte for byte, so a stale or partial copy cannot pass for it.
# 2. The installed data is scored against the 1.4.8 client's own line-of-sight verdicts from the
#    packet captures (score_los_client_verdicts.py). The generated release agreed on 97.8% of
#    2,557 reports and the prebuilt files on 96.9% (December 16), so the bar depends on which is
#    installed. -CompareRoot scores a second set on the same reports for a head-to-head count.
param(
    [string]$LosRoot = (Join-Path $PSScriptRoot '../../bin/Release/los'),
    [string]$ReleaseRoot = (Join-Path $PSScriptRoot '../../deps/los-generated'),
    [string]$Dll = (Join-Path $PSScriptRoot '../../WorldServer/WarZone64.dll'),
    [string]$CaptureRoot = 'D:/Repos/Shmerrick/WAR-RE-Toolkit/libs/protocolservices/Packet Logs',
    [string]$CompareRoot,
    [double]$MinAgreement = -1
)
$ErrorActionPreference = 'Stop'
$LosRoot = (Resolve-Path -LiteralPath $LosRoot).Path
$Dll = (Resolve-Path -LiteralPath $Dll).Path
$CaptureRoot = (Resolve-Path -LiteralPath $CaptureRoot).Path

$sums = Join-Path $ReleaseRoot 'SHA256SUMS'
$release = Test-Path -LiteralPath $sums
if ($release) {
    $checked = 0
    foreach ($line in Get-Content -LiteralPath $sums) {
        if ($line -notmatch '^([0-9a-f]{64}) \*?(\S+)$') { throw "Unreadable SHA256SUMS line: $line" }
        $file = Join-Path $LosRoot $Matches[2]
        if (!(Test-Path -LiteralPath $file)) { throw "Release file missing from the build output: $file" }
        $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($hash -ne $Matches[1]) { throw "Build output differs from the release: $file. Rebuild WorldServer." }
        $checked++
    }
    if ($checked -lt 223) { throw "SHA256SUMS lists $checked files; the release has 223." }
    Write-Output "Release installed: $checked files match SHA256SUMS."
}
if ($MinAgreement -lt 0) { $MinAgreement = if ($release) { 0.975 } else { 0.965 } }

$work = Join-Path ([IO.Path]::GetTempPath()) ('ProjectWAR-LosRelease-' + [Guid]::NewGuid().ToString('N'))
try {
    $compare = @()
    if ($CompareRoot) { $compare = @('--compare-root', (Resolve-Path -LiteralPath $CompareRoot).Path) }
    $output = & py -3 -I (Join-Path $PSScriptRoot 'score_los_client_verdicts.py') --captures $CaptureRoot --dll $Dll `
        --los-root $LosRoot @compare --min-agreement $MinAgreement --work $work 2>&1
    $code = $LASTEXITCODE
    $output | Where-Object { "$_" -match '^\{|agrees with the client|No ' } | ForEach-Object { Write-Output "$_" }
    if ($code -ne 0) { throw 'Installed LOS data failed the client line-of-sight comparison.' }
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
