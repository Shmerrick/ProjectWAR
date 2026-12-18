[CmdletBinding(DefaultParameterSetName='Live')]
param(
    [Parameter(Mandatory,ParameterSetName='Live')][Diagnostics.Process]$Game,
    [Parameter(Mandatory,ParameterSetName='Replay')][string[]]$Frames,
    [string]$Plan = (Join-Path $PSScriptRoot 'plans/realm-start.json'),
    [ValidateSet('Order','Destruction')][string]$Realm = 'Order',
    [string]$ReportDir,
    [ValidateRange(1,300)][int]$StepTimeoutSeconds = 180,
    [scriptblock]$CheckRun
)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'LocalVision.psm1')
$route = Read-VisionPlan $Plan $Realm
$live = $PSCmdlet.ParameterSetName -eq 'Live'
if ($live) {
    if ($Game.ProcessName -ne 'WAR') { throw 'Select the WAR game process.' }
    if (!(New-Object -ComObject WScript.Shell).AppActivate($Game.Id)) { throw 'Unable to focus the selected WAR window.' }
    Start-Sleep -Milliseconds 200
    if (!('PlaytestWindow' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'PlaytestWindow.cs') -ReferencedAssemblies System.Drawing }
}
if (!$ReportDir) { $ReportDir = Join-Path $env:LOCALAPPDATA ('ProjectWAR/RenderedPlaytests/'+[guid]::NewGuid().ToString('N')) }
[void][IO.Directory]::CreateDirectory($ReportDir)
$log = Join-Path $ReportDir 'vision.jsonl'
if (Test-Path -LiteralPath $log) { throw 'Use a new report directory for each vision run.' }
Write-Host "Local vision report at $log"
$frameIndex = 0
$bitmap = $null
$lastFocus = $null
$keys = @{Tab=9; Space=32; Escape=27; Enter=13}
try {
    for ($i = 0; $i -lt $route.steps.Count; $i++) {
        $step = $route.steps[$i]
        $target = if ($step.template) { Split-Path -Leaf $step.template } else { $step.text }
        $deadline = [DateTime]::UtcNow.AddSeconds($StepTimeoutSeconds)
        $path = Join-Path $ReportDir ('step-{0:D2}.png' -f ($i+1))
        $hits = @()
        $stable = $null
        do {
            if ($CheckRun) { & $CheckRun }
            if ($bitmap) { $bitmap.Dispose(); $bitmap = $null }
            if ($live) {
                try { $bitmap = [PlaytestWindow]::CaptureVisible($Game) }
                catch {
                    $focusError = $_.Exception
                    while ($focusError.InnerException -and $focusError.Message -ne 'WAR must be the foreground window.') { $focusError = $focusError.InnerException }
                    if ($focusError.Message -ne 'WAR must be the foreground window.' -or $Game.HasExited) { throw }
                    if ([DateTime]::UtcNow -ge $deadline) { throw "WAR lost the foreground and did not get it back. $($focusError.InnerException.Message)" }
                    # Take it back rather than wait: an unattended run owns the desktop until it ends.
                    if (!$lastFocus -or $lastFocus.ElapsedMilliseconds -ge 2000) {
                        $lastFocus = [Diagnostics.Stopwatch]::StartNew()
                        [void](New-Object -ComObject WScript.Shell).AppActivate($Game.Id)
                    }
                    $stable = $null
                    Start-Sleep -Milliseconds 350
                    continue
                }
                $size = $bitmap.Size
            } else {
                if ($frameIndex -ge $Frames.Count) { throw "Recording ended waiting for '$target'." }
                $path = (Get-Item -LiteralPath $Frames[$frameIndex++]).FullName
            }
            if ($step.text -or $step.guard -or $step.absent) {
                $view = Read-VisionFrame -Path $path -Bitmap $bitmap
            } elseif ($live) { $view = $size } else {
                Add-Type -AssemblyName System.Drawing
                $image = [Drawing.Image]::FromFile($path)
                try { $view = $image.Size } finally { $image.Dispose() }
            }
            $difference = $null
            if ($step.template) {
                if (!('VisionTemplate' -as [type])) { Add-Type -Path "$PSScriptRoot/VisionTemplate.cs" -ReferencedAssemblies System.Drawing }
                $difference = if ($live) { [VisionTemplate]::Difference($bitmap, $step.region, $step.template) }
                    else { [VisionTemplate]::Difference($path, $step.region, $step.template) }
                $threshold = if ($null -eq $step.maxDifference) { 0.08 } else { $step.maxDifference }
                $hits = @()
                if ($difference -le $threshold) {
                    $box = $step.region
                    $hits = @([pscustomobject]@{X=[int](($box[0]+$box[2])*$view.Width/2); Y=[int](($box[1]+$box[3])*$view.Height/2)})
                }
            } else { $hits = @(Find-VisionText $view $step.text $step.region) }
            $matched = $hits.Count -eq 1 -or ($step.action -eq 'observe' -and $hits.Count -gt 0)
            if ($matched -and (!$step.guard -or @(Find-VisionText $view $step.guard).Count) -and
                (!$step.absent -or !@(Find-VisionText $view $step.absent).Count)) {
                if (!$live -or !$step.settleMs) { break }
                if (!$stable) { $stable = [Diagnostics.Stopwatch]::StartNew() }
                if ($stable.ElapsedMilliseconds -ge $step.settleMs) { break }
            } else { $stable = $null }
            if ([DateTime]::UtcNow -ge $deadline) {
                if ($bitmap) { $bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png) }
                throw "Timed out waiting for '$target' and its screen conditions. See $path"
            }
            if ($live) { Start-Sleep -Milliseconds 350 }
        } while ($true)
        $x = $hits[0].X
        $y = $hits[0].Y
        if ($step.point) { $x = [int][Math]::Floor($step.point[0]*$view.Width); $y = [int][Math]::Floor($step.point[1]*$view.Height) }
        if ($live) {
            $bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)
            if ($CheckRun) { & $CheckRun }
            switch ($step.action) {
                'partyCommand' { [PlaytestWindow]::PartyCommand($Game,$step.verb,$step.character) }
                'gmCommand' { [PlaytestWindow]::GmCommand($Game,$step.command) }
                'click' { [PlaytestWindow]::Click($Game,$x,$y,$size,$false) }
                'rightClick' { [PlaytestWindow]::Click($Game,$x,$y,$size,$true) }
                'key' {
                    $vk = if ($keys.ContainsKey($step.key)) { $keys[$step.key] } else { [int][char]$step.key }
                    [PlaytestWindow]::HoldKey($Game,$vk,$step.milliseconds)
                }
            }
        }
        [ordered]@{time=[DateTimeOffset]::Now.ToString('o');step=$i+1;target=$target;difference=$difference;action=$step.action;
            key=$step.key;verb=$step.verb;character=$step.character;command=$step.command;x=$x;y=$y;mode=$PSCmdlet.ParameterSetName;frame=$path} | ConvertTo-Json -Compress | Add-Content $log -Encoding UTF8
        if ($live) { Start-Sleep -Milliseconds 300 }
    }
    [ordered]@{event='completed';plan=$route.name;steps=$route.steps.Count;mode=$PSCmdlet.ParameterSetName} |
        ConvertTo-Json -Compress | Add-Content $log -Encoding UTF8
    Write-Host "$($route.steps.Count) local vision steps completed."
} catch {
    [ordered]@{event='failed';step=$i+1;detail=$_.Exception.Message} | ConvertTo-Json -Compress | Add-Content $log -Encoding UTF8
    throw
} finally { if ($bitmap) { $bitmap.Dispose() } }
