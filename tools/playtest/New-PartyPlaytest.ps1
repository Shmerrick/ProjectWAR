param(
    [Parameter(Mandatory)][string]$SharedRoot,
    [Parameter(Mandatory)][ValidateCount(2,6)][string[]]$Characters,
    [ValidateSet('Tank','Healer','Damage')][string[]]$Roles,
    [string]$Scenario = (Join-Path $PSScriptRoot 'plans/gunbad-party.json'),
    [ValidateSet('Order','Destruction')][string]$Realm = 'Order',
    [ValidateRange(10,1800)][int]$TimeoutSeconds = 300,
    [switch]$Replay
)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'LocalVision.psm1')
if (@($Characters | Where-Object { $_ -cnotmatch '\A[A-Za-z]{3,24}\z' }).Count -or
    @($Characters | Sort-Object -Unique).Count -ne $Characters.Count) { throw 'Provide unique character names, leader first.' }
if (!$Roles) { $Roles = @('Tank') + @('Damage') * ($Characters.Count - 1) }
if ($Roles.Count -ne $Characters.Count) { throw 'Specify one role for each character.' }
$file = Get-Item -LiteralPath $Scenario
$scenarioData = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
if ($scenarioData.requiresSingleTank -and @($Roles -eq 'Tank').Count -ne 1) {
    throw 'This scenario requires exactly one tank.'
}
if (!$scenarioData.name -or !$scenarioData.phases -or $scenarioData.phases.Count -gt 64) { throw 'Expected a named scenario with 1 to 64 phases.' }
$root = Get-Item -LiteralPath $SharedRoot
if (!$root.PSIsContainer) { throw 'SharedRoot must be a directory accessible to each participant.' }
$run = Join-Path $root.FullName ('party-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$tankIndex = [array]::IndexOf([string[]]@($Roles | ForEach-Object { $_.ToLowerInvariant() }), 'tank')
$phases = @()
foreach ($phase in $scenarioData.phases) {
    if (!$phase.name) { throw 'Every party phase needs a name.' }
    $inviting = $phase.eachGuest -eq $true
    $guests = if ($inviting) { 1..($Characters.Count-1) } else { -1 }
    foreach ($guest in $guests) {
        $index = $phases.Count + 1
        $phaseDir = Join-Path $run ('phase-{0:D2}' -f $index)
        [void][IO.Directory]::CreateDirectory($phaseDir)
        $active = @()
        for ($slot = 0; $slot -lt $Characters.Count; $slot++) {
            if ($inviting -and $slot -ne 0 -and $slot -ne $guest) { continue }
            $side = if ($slot -eq 0) { 'leader' } else { 'member' }
            $steps = $phase.($Roles[$slot])
            if (!$steps) { $steps = $phase.$side }
            if (!$steps) { $steps = $phase.all }
            if (!$steps) { throw "Missing steps for $side ($($Roles[$slot])) in '$($phase.name)'." }
            $expanded = @()
            foreach ($original in $steps) {
                $step = $original | ConvertTo-Json -Depth 8 -Compress | ConvertFrom-Json
                foreach ($field in 'text','guard','absent','character') {
                    if (!$step.$field) { continue }
                    $v = $step.$field.Replace('{self}', $Characters[$slot]).Replace('{leader}', $Characters[0])
                    if ($guest -ge 0) { $v = $v.Replace('{guest}', $Characters[$guest]) }
                    if ($tankIndex -ge 0) { $v = $v.Replace('{tank}', $Characters[$tankIndex]) }
                    if ($v -match '\{(guest|tank)\}') { throw "Unresolved party member in '$v'." }
                    $step.$field = $v
                }
                if ($step.template) {
                    $inputFile = Get-Item -LiteralPath (Join-Path $file.DirectoryName $step.template)
                    $step.template = "slot-$slot-step-$($expanded.Count).png"
                    Copy-Item -LiteralPath $inputFile.FullName -Destination (Join-Path $phaseDir $step.template)
                }
                if ($step.action -eq 'partyCommand' -and $step.character -notin $Characters) { throw 'Party commands must target a roster member.' }
                $expanded += $step
            }
            $planPath = Join-Path $phaseDir "slot-$slot.json"
            @{name=$phase.name;steps=$expanded} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $planPath -Encoding UTF8
            $null = Read-VisionPlan $planPath $Realm
            $active += $slot
        }
        $label = if ($inviting) { "$($phase.name) ($($Characters[$guest]))" } else { $phase.name }
        $phases += [ordered]@{name=$label;directory=(Split-Path -Leaf $phaseDir);participants=$active}
    }
}
$mode = if ($Replay) { 'Replay' } else { 'Live' }
$manifest = [ordered]@{version=1;scenario=$scenarioData.name;mode=$mode;realm=$Realm;characters=$Characters;
    roles=$Roles;timeoutSeconds=$TimeoutSeconds;phases=$phases}
$manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'manifest.tmp') -Encoding UTF8
[IO.File]::Move((Join-Path $run 'manifest.tmp'), (Join-Path $run 'manifest.json'))
Write-Output $run
