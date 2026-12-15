param([string]$SharedRoot = $env:TEMP)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$fixture = Join-Path $SharedRoot ('war-party-test-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($fixture)
$characters = @('Thorgrim','Alrika')
function New-Frame($Path,$Own,$Peer,$Zone,[bool]$Prompt,[string]$Target='') {
    $bitmap = New-Object Drawing.Bitmap 1000,600
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $font = New-Object Drawing.Font 'Arial',22
    try {
        $graphics.Clear([Drawing.Color]::White)
        $brush = [Drawing.Brushes]::Black
        $graphics.DrawString($Own,$font,$brush,20,12)
        $graphics.DrawString($Peer,$font,$brush,220,160)
        $graphics.DrawString($Zone,$font,$brush,680,12)
        if ($Target) { $graphics.DrawString($Target,$font,$brush,490,65) }
        if ($Prompt) { $graphics.DrawString('Accept',$font,$brush,450,260) }
        $bitmap.Save($Path,[Drawing.Imaging.ImageFormat]::Png)
    } finally { $graphics.Dispose(); $font.Dispose(); $bitmap.Dispose() }
}

$combatNames = @('Thorgrim','Alrika','Borin')
foreach ($roles in @('Tank','Tank','Damage'), @('Healer','Damage','Damage')) {
    try {
        & "$PSScriptRoot/New-PartyPlaytest.ps1" -SharedRoot $fixture -Characters $combatNames -Roles $roles -Scenario "$PSScriptRoot/plans/gunbad-combat.json" -Replay
        throw 'Invalid tank count accepted.'
    } catch {
        if ($_.Exception.Message -ne 'This scenario requires exactly one tank.') { throw }
    }
}
$combat = & "$PSScriptRoot/New-PartyPlaytest.ps1" -SharedRoot $fixture -Characters $combatNames -Roles Tank,Healer,Damage -Scenario "$PSScriptRoot/plans/gunbad-combat.json" -Replay -TimeoutSeconds 60
$manifest = Get-Content "$combat/manifest.json" -Raw | ConvertFrom-Json
# A party row alone must never authorize the healer's key press.
$partyOnly = Join-Path $fixture 'party-only.png'
New-Frame $partyOnly 'Alrika' 'Thorgrim' 'Mount Gunbad' $false
$healerReport = Join-Path $fixture 'missing-healer-target'
try {
    & "$PSScriptRoot/Invoke-LocalVision.ps1" -Plan "$combat/phase-05/slot-1.json" -Frames @($partyOnly,$partyOnly) -ReportDir $healerReport
    throw 'Party row was mistaken for the selected heal target.'
} catch {
    if ($_.Exception.Message -ne "Recording ended waiting for 'Thorgrim'.") { throw }
}
$firstEvent = Get-Content "$healerReport/vision.jsonl" -TotalCount 1 | ConvertFrom-Json
if ($firstEvent.event -ne 'failed' -or $firstEvent.step -ne 1) { throw 'Healer acted without a selected target.' }
$jobs = @()
try {
    for ($slot=0; $slot -lt 3; $slot++) {
        $frames = Join-Path $combat "recording-$slot"
        foreach ($phase in $manifest.phases) {
            if ($slot -notin $phase.participants) { continue }
            $dir = Join-Path $frames $phase.directory
            [void][IO.Directory]::CreateDirectory($dir)
            $peer = if ($slot -gt 0) { 'Thorgrim' } elseif ($phase.directory -eq 'phase-02') { 'Borin' } else { 'Alrika' }
            $target = if ($slot -eq 1) { 'Thorgrim' } else { 'Foul Mouf' }
            $plan = Get-Content "$combat/$($phase.directory)/slot-$slot.json" -Raw | ConvertFrom-Json
            for ($frame=1; $frame -le $plan.steps.Count; $frame++) {
                New-Frame (Join-Path $dir "$frame.png") $combatNames[$slot] $peer 'Mount Gunbad' $false $target
            }
        }
        $jobs += Start-Job -ArgumentList "$PSScriptRoot/Join-PartyPlaytest.ps1",$combat,$combatNames[$slot],$frames -ScriptBlock {
            param($script,$path,$name,$recording)
            & $script -Run $path -Character $name -FramesDirectory $recording
        }
    }
    $null = Wait-Job $jobs -Timeout 90
    $result = Get-Content "$combat/result.json" -Raw | ConvertFrom-Json
    if ($result.status -ne 'passed' -or @($jobs | Where-Object State -ne Completed).Count) { throw "Combat replay failed in $combat" }
    $assist = Get-Content "$combat/phase-04/evidence-2/vision.jsonl" -TotalCount 1 | ConvertFrom-Json
    if ($assist.verb -ne 'assist' -or $assist.character -ne 'Thorgrim') { throw 'Damage worker did not assist the designated tank.' }
    Write-Host "Verified three-role combat replay in $combat"
} finally {
    if ($jobs.Count) { $jobs | Stop-Job; $jobs | Remove-Job }
}
foreach ($failure in $false,$true) {
    $run = & "$PSScriptRoot/New-PartyPlaytest.ps1" -SharedRoot $fixture -Characters $characters -Replay -TimeoutSeconds 60
    $jobs = @()
    try {
        for ($slot=0; $slot -lt 2; $slot++) {
            $frames = Join-Path $run "recording-$slot"
            foreach ($phase in 1..4) {
                $dir = Join-Path $frames ('phase-{0:D2}' -f $phase)
                [void][IO.Directory]::CreateDirectory($dir)
                $count = if ($phase -in 2,3) { 2 } else { 1 }
                foreach ($frame in 1..$count) {
                    $inside = ($phase -eq 4 -or ($phase -eq 3 -and $frame -eq 2)) -and !($failure -and $slot -eq 1)
                    $zone = if ($inside) { 'Gunbad Nursery' } else { 'Mount Gunbad' }
                    New-Frame (Join-Path $dir "$frame.png") $characters[$slot] $characters[1-$slot] $zone ($phase -eq 2 -and $frame -eq 1)
                }
            }
            $jobs += Start-Job -ArgumentList "$PSScriptRoot/Join-PartyPlaytest.ps1",$run,$characters[$slot],$frames -ScriptBlock {
                param($script,$path,$name,$recording)
                & $script -Run $path -Character $name -FramesDirectory $recording
            }
            if ($slot -eq 0) {
                $wait = [Diagnostics.Stopwatch]::StartNew()
                while (!(Test-Path "$run/ready-0.json") -and $wait.Elapsed.TotalSeconds -lt 15 -and $jobs[0].State -eq 'Running') { Start-Sleep -Milliseconds 150 }
                if (!(Test-Path "$run/ready-0.json")) { Receive-Job $jobs[0]; throw 'Leader did not register.' }
                if (Test-Path "$run/phase-01/done-0.json") { throw 'Leader advanced before the guest registered.' }
            }
        }
        $null = Wait-Job $jobs -Timeout 90
        $result = Get-Content "$run/result.json" -Raw | ConvertFrom-Json
        if ($failure) {
            if ($result.status -ne 'failed' -or $result.character -ne 'Alrika' -or
                $result.phase -ne 'Cross the Nursery threshold' -or @($jobs | Where-Object State -ne Failed).Count -or
                (Test-Path "$run/phase-04/done-0.json")) { throw "Failure propagation failed in $run" }
        } else {
            if ($result.status -ne 'passed' -or @($jobs | Where-Object State -ne Completed).Count) { throw "Replay failed in $run" }
            foreach ($slot in 0,1) {
                $events = Get-Content "$run/phase-02/evidence-$slot/vision.jsonl" | ForEach-Object { $_ | ConvertFrom-Json }
                if ($events[-1].event -ne 'completed' -or $events[0].mode -ne 'Replay') { throw 'Missing replay evidence.' }
                if ($slot -eq 0 -and ($events[0].verb -ne 'invite' -or $events[0].character -ne 'Alrika')) { throw 'Wrong invitation.' }
                if ($slot -eq 1 -and $events[0].action -ne 'click') { throw 'Missing guest acceptance.' }
            }
        }
        Write-Host "Verified $($result.status) replay in $run"
    } finally {
        if ($jobs.Count) { $jobs | Stop-Job; $jobs | Remove-Job }
    }
}
