param(
    [string]$BuildRoot = (Join-Path $PSScriptRoot '../../bin/Release'),
    [switch]$Build,
    [string]$MSBuild,
    [string]$MySqlBin,
    [string]$SevenZip,
    [ValidateSet('Full', 'Dungeons')]
    [string]$Suite = 'Full',
    [string]$ReportRoot = [IO.Path]::GetTempPath()
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$runId = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0,8)
$logDir = [IO.Directory]::CreateDirectory((Join-Path $ReportRoot "ProjectWAR-validation-$runId")).FullName
$started = [DateTime]::UtcNow
$results = [Collections.Generic.List[object]]::new()
$buildResult = 'Skipped'
$failure = $null
$lock = $null
$commit = $null
Write-Host "Running $Suite validation. Logs: $logDir"

try {
    # Concurrent runs can use the same reserved character and compiled fixture executables.
    $lockPath = Join-Path ([IO.Path]::GetTempPath()) 'ProjectWAR-validation.lock'
    $lock = [IO.File]::Open($lockPath, 'OpenOrCreate', 'ReadWrite', 'None')
    if (Get-Command git -ErrorAction SilentlyContinue) {
        $commit = & git -C $repo rev-parse --verify HEAD 2>$null
    }

    if ($Build) {
        $buildResult = 'FAIL'
        if (!$MSBuild) {
            $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
            $MSBuild = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\amd64\MSBuild.exe' | Select-Object -First 1
            if (!$MSBuild) { throw 'Could not locate Visual Studio MSBuild. Supply -MSBuild with its full path.' }
        }
        $log = Join-Path $logDir 'build.log'
        $outputArgs = @()
        if ($PSBoundParameters.ContainsKey('BuildRoot')) {
            $outputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($BuildRoot)
            $outputArgs = @("/p:OutDir=$outputDirectory/")
        }
        & $MSBuild (Join-Path $repo 'ProjectWAR.sln') /p:Platform=x64 /p:Configuration=Release @outputArgs /t:Build /m /nologo /verbosity:minimal *> $log
        if ($LASTEXITCODE -ne 0 -or (Select-String -LiteralPath $log -Pattern ': warning ' -Quiet)) {
            throw "Build failed or produced warnings. See $log"
        }
        $buildResult = 'PASS'
        Write-Host 'PASS: Release/x64 build with no warnings.'
    }

    if ($Suite -eq 'Dungeons') {
        $scripts = foreach ($name in 'Test-PublicQuestData', 'Test-ArchiveRecovery', 'Test-ClientDataMatrix', 'Test-CrashWindowPersistence') {
            Get-Item -LiteralPath (Join-Path $PSScriptRoot "$name.ps1")
        }
    } else {
        $scripts = @(Get-ChildItem -Path $PSScriptRoot -Filter 'Test-*.ps1' | Sort-Object Name) + @(Get-Item (Join-Path $PSScriptRoot 'Get-BugTrackerSummary.ps1'))
    }
    foreach ($script in $scripts) {
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $log = Join-Path $logDir ($script.BaseName + '.log')
        $arguments = @('-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', $script.FullName)
        if ((Get-Command $script.FullName).Parameters.ContainsKey('BuildRoot')) {
            $arguments += @('-BuildRoot', $BuildRoot)
        }
        if ($MySqlBin -and $script.BaseName -eq 'Test-DatabaseRestore') {
            $arguments += @('-MySqlBin', $MySqlBin)
        }
        if ($SevenZip -and $script.BaseName -eq 'Test-DatabaseRestore') {
            $arguments += @('-SevenZip', $SevenZip)
        }
        # Windows PowerShell wraps child stderr as error records. Preserve them in the log.
        $ErrorActionPreference = 'Continue'
        & powershell.exe @arguments *> $log
        $code = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        $result = if ($code -eq 0) { 'PASS' } else { 'FAIL' }
        $results.Add([pscustomobject]@{ Check = $script.BaseName; Result = $result; ExitCode = $code; Seconds = [Math]::Round($timer.Elapsed.TotalSeconds, 1); Log = $log })
        Write-Host "$result $($script.BaseName)"
    }
} catch {
    $failure = $_.Exception.Message
    Write-Host "FAIL: $failure"
} finally {
    if ($lock) { $lock.Dispose() }
}
$failed = @($results | Where-Object Result -eq 'FAIL').Count
$passed = !$failure -and $results.Count -gt 0 -and $failed -eq 0
$report = [ordered]@{
    Suite = $Suite; Passed = $passed; Build = $buildResult; Error = $failure; CheckoutHead = $commit
    StartedUtc = $started.ToString('o'); FinishedUtc = [DateTime]::UtcNow.ToString('o')
    Checks = $results.ToArray()
}
$report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $logDir 'summary.json') -Encoding UTF8
@(
    "$Suite tests: $(if ($passed) { 'PASS' } else { 'FAIL' })"
    "Release build: $buildResult"
    if ($failure) { $failure }
    foreach ($row in $results) { "$($row.Result)  $($row.Check) ($($row.Seconds)s)  $($row.Log)" }
) | Set-Content -LiteralPath (Join-Path $logDir 'summary.txt') -Encoding UTF8
Write-Host ("{0} of {1} checks passed. Report: {2}" -f ($results.Count - $failed), $results.Count, (Join-Path $logDir 'summary.json'))
if (!$passed) { exit 1 }
