[CmdletBinding(DefaultParameterSetName='Live')]
param(
    [Parameter(Mandatory)][string]$Run,
    [Parameter(Mandatory)][string]$Character,
    [Parameter(Mandatory,ParameterSetName='Live')][Diagnostics.Process]$Game,
    [Parameter(Mandatory,ParameterSetName='Replay')][string]$FramesDirectory
)
$ErrorActionPreference = 'Stop'
$Run = (Get-Item -LiteralPath $Run).FullName
$manifest = Get-Content -LiteralPath (Join-Path $Run 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$mode = $PSCmdlet.ParameterSetName
if ($manifest.version -ne 1 -or $manifest.mode -ne $mode) { throw 'Worker mode or manifest version mismatch.' }
$slot = -1
for ($i=0; $i -lt $manifest.characters.Count; $i++) { if ($manifest.characters[$i] -eq $Character) { $slot=$i; break } }
if ($slot -lt 0) { throw 'Character is not in the run roster.' }
if ($mode -eq 'Live' -and ($Game.HasExited -or $Game.ProcessName -ne 'WAR')) { throw 'Select a running WAR client.' }
if ($mode -eq 'Replay') { $FramesDirectory = (Get-Item -LiteralPath $FramesDirectory).FullName }
$terminal = Join-Path $Run 'result.json'

function Publish-Record([string]$Path, $Record, [switch]$FirstWins) {
    $temp = "$Path.$([guid]::NewGuid().ToString('N')).tmp"
    try {
        $Record | ConvertTo-Json -Depth 8 -Compress | Set-Content -LiteralPath $temp -Encoding UTF8
        try { [IO.File]::Move($temp,$Path) }
        catch { if (!$FirstWins -or !(Test-Path -LiteralPath $Path)) { throw } }
    } finally { if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp } }
}

$timer = [Diagnostics.Stopwatch]::StartNew()
function Assert-PartyActive {
    if (Test-Path -LiteralPath $terminal) {
        $state = Get-Content -LiteralPath $terminal -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($state.status -ne 'passed') { throw "Party stopped at '$($state.phase)' on $($state.character): $($state.reason)" }
    }
    if ($timer.Elapsed.TotalSeconds -ge $manifest.timeoutSeconds) { throw "Timed out at '$phaseName'." }
}
function Wait-ForRoster([string]$Directory,[string]$Prefix) {
    do {
        Assert-PartyActive
        $missing = @()
        for ($j=0; $j -lt $manifest.characters.Count; $j++) {
            if (!(Test-Path -LiteralPath (Join-Path $Directory "$Prefix-$j.json"))) { $missing += $manifest.characters[$j] }
        }
        if (!$missing.Count) { return }
        Start-Sleep -Milliseconds 250
    } while ($true)
}

$phaseName = 'registration'
if (Test-Path -LiteralPath $terminal) { throw 'Run is already closed. Create a new run.' }
$claim = @{character=$manifest.characters[$slot];role=$manifest.roles[$slot];hostName=$env:COMPUTERNAME;mode=$mode}
# Atomic rename prevents two workers from taking the same slot. A duplicate caller cannot cancel the original.
Publish-Record (Join-Path $Run "worker-$slot.json") $claim
try {
    if ($mode -eq 'Live') {
        Publish-Record (Join-Path $Run "host-$env:COMPUTERNAME.json") $claim
    }
    Publish-Record (Join-Path $Run "ready-$slot.json") $claim
    Wait-ForRoster $Run 'ready'
    foreach ($phase in $manifest.phases) {
        $timer.Restart()
        $phaseName = $phase.name
        Assert-PartyActive
        $dir = Join-Path $Run $phase.directory
        $plan = Join-Path $dir "slot-$slot.json"
        $evidence = $null
        if ($slot -in $phase.participants) {
            $evidence = "evidence-$slot"
            $argsForVision = @{Plan=$plan;Realm=$manifest.realm;ReportDir=(Join-Path $dir $evidence);
                StepTimeoutSeconds=[Math]::Min(300,[int]$manifest.timeoutSeconds);CheckRun={ Assert-PartyActive }}
            if ($mode -eq 'Live') { $argsForVision.Game = $Game }
            else {
                $recording = Join-Path $FramesDirectory $phase.directory
                $argsForVision.Frames = @((Get-ChildItem -LiteralPath $recording -File -Filter '*.png' | Sort-Object Name).FullName)
                if (!$argsForVision.Frames.Count) { throw "No frames in $recording" }
            }
            & (Join-Path $PSScriptRoot 'Invoke-LocalVision.ps1') @argsForVision
        }
        Assert-PartyActive
        Publish-Record (Join-Path $dir "done-$slot.json") @{character=$Character;phase=$phaseName;evidence=$evidence;utc=[DateTime]::UtcNow.ToString('o')}
        Wait-ForRoster $dir 'done'
    }
    Publish-Record $terminal @{status='passed';scenario=$manifest.scenario;mode=$mode;characters=$manifest.characters;phases=$manifest.phases} -FirstWins
    $result = Get-Content -LiteralPath $terminal -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($result.status -ne 'passed') { throw $result.reason }
    Write-Output "Party run passed ($mode): $terminal"
} catch {
    Publish-Record $terminal @{status='failed';scenario=$manifest.scenario;mode=$mode;character=$Character;phase=$phaseName;reason=$_.Exception.Message} -FirstWins
    throw
}
