param(
    [ValidateSet('BastionStair','MountGunbad')]
    [string]$Dungeon = 'MountGunbad',
    [ValidateSet('Order','Destruction')]
    [string]$Realm = 'Order',
    [string]$ClientRoot,
    [string]$LauncherPath = (Join-Path $PSScriptRoot '../../bin/Release/Launcher/Launcher.exe'),
    [pscredential]$Credential,
    [ValidateSet('Vision','Agent','Guided')]
    [string]$Controller = 'Vision',
    [string]$VisionPlan = (Join-Path $PSScriptRoot 'plans/realm-start.json'),
    [ValidateRange(1,2000)][int]$MaxDecisions = 120,
    [switch]$Run
)

$ErrorActionPreference = 'Stop'
# .NET Framework's Process writes Console.InputEncoding's byte-order mark into every redirected
# standard input as the child starts. Under a UTF-8 console that put a mark before the launcher's
# login and before the services' .exit, so neither was understood.
try { [Console]::InputEncoding = New-Object Text.UTF8Encoding($false) } catch { }
if ($Controller -eq 'Vision' -and $PSBoundParameters.ContainsKey('Dungeon')) {
    throw 'Select a local test with -VisionPlan. The built-in dungeon routes use -Controller Agent or Guided.'
}
$stages = if ($Dungeon -eq 'MountGunbad') {
    'Enter Mount Gunbad through the Normal entrance.',
    'Enter the Squig Nursery. Complete the slime objective and reach Stage III.',
    'Defeat Foul Mouf and check quest completion and chest interaction.',
    'Return through the portal to Mount Gunbad.'
} else {
    'Enter Bastion Stair through the Normal entrance.',
    'Defeat twelve beastmen and check that Arena Challenges opens.',
    'Complete the waves and check Trail of Carnage credit.',
    'Defeat the three Ragekeepers and check the chamber lighting.',
    'Fight the Bloodbeast and inspect the encounter outcome.'
}
if (!$Run) {
    if ($Controller -eq 'Vision') {
        $preview = Get-Content -Raw -LiteralPath $VisionPlan -Encoding UTF8 | ConvertFrom-Json
        Write-Output "$($preview.name) ($Realm, local vision)"
        $preview.steps | Select-Object action,text,guard,absent
        return
    }
    Write-Output "Normal $Dungeon ($Realm), $Controller control"
    $stages
    return
}

if (!$ClientRoot) { throw 'Supply -ClientRoot pointing to a working copy of the game.' }
if ($Controller -eq 'Vision') {
    if ($PSVersionTable.PSEdition -ne 'Desktop') { throw 'Use Windows PowerShell 5.1 for local vision.' }
    Import-Module (Join-Path $PSScriptRoot 'LocalVision.psm1')
    $visionRoute = Read-VisionPlan $VisionPlan $Realm
}
if ($Controller -eq 'Agent') {
    if ($PSVersionTable.PSEdition -ne 'Desktop') { throw 'Use Windows PowerShell 5.1 for rendered agent control.' }
    $null = Get-Command codex -CommandType Application,ExternalScript -ErrorAction Stop
}
$war = (Get-Item -LiteralPath (Join-Path $ClientRoot 'WAR.exe')).FullName
$launcher = Get-Item -LiteralPath $LauncherPath
if (Get-Process -Name WAR -ErrorAction SilentlyContinue) { throw 'Close the existing WAR client before starting this run.' }

$reportDir = Join-Path $env:LOCALAPPDATA ('ProjectWAR/RenderedPlaytests/' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($reportDir)
$report = Join-Path $reportDir 'events.jsonl'
function Write-Event([string]$Name, [string]$Detail) {
    [ordered]@{time = [DateTimeOffset]::Now.ToString('o'); event = $Name; detail = $Detail} |
        ConvertTo-Json -Compress | Add-Content -LiteralPath $report -Encoding UTF8
}

Write-Host "Playtest report at $report"
if ($Controller -eq 'Vision') { Write-Event 'started' "$($visionRoute.name) / $Realm" }
else { Write-Event 'started' "$Dungeon Normal / $Realm" }
try {
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = $launcher.FullName
    $start.WorkingDirectory = $launcher.DirectoryName
    $start.UseShellExecute = $false
    $start.EnvironmentVariables['PROJECTWAR_CLIENT_ROOT'] = Split-Path -Parent $war
    if ($Credential) {
        $start.RedirectStandardInput = $true
        $start.Arguments = '--local-playtest-login'
    }
    $process = [Diagnostics.Process]::Start($start)
    Write-Event 'launcher' "PID $($process.Id)"
    if ($Credential) {
        $writer = [IO.BinaryWriter]::new($process.StandardInput.BaseStream)
        try {
            $writer.Write([string]$Credential.UserName)
            $writer.Write([string]$Credential.GetNetworkCredential().Password)
        } finally { $writer.Dispose() }
    } else {
        Write-Host 'Sign in using the local login button in the launcher.'
    }
    $deadline = [DateTime]::UtcNow.AddMinutes(5)
    do {
        $game = Get-Process -Name WAR -ErrorAction SilentlyContinue |
            Where-Object { $_.Path -eq $war } | Select-Object -First 1
        if (!$game) { Start-Sleep -Milliseconds 300 }
    } until ($game -or [DateTime]::UtcNow -ge $deadline)
    if (!$game) { throw 'The selected client did not start within five minutes. Check the launcher and local services.' }
    Write-Event 'client' "PID $($game.Id)"
    $checks = @("Enter the world with your $Realm character.",
        'Walk forward with W and verify the changed position in the rendered world.') + $stages
    if ($Controller -in 'Vision','Agent') {
        $deadline = [DateTime]::UtcNow.AddMinutes(1)
        do {
            $game.Refresh()
            if ($game.HasExited) { throw 'WAR exited before creating its main window.' }
            $ready = $game.MainWindowHandle -ne [IntPtr]::Zero -and $game.MainWindowTitle -like 'Warhammer: Age*'
            if (!$ready) { Start-Sleep -Milliseconds 200 }
        } until ($ready -or [DateTime]::UtcNow -ge $deadline)
        if (!$ready) { throw 'Timed out waiting for the main WAR window after the splash screen.' }
        if (!(New-Object -ComObject WScript.Shell).AppActivate($game.Id)) { throw 'Unable to focus the WAR window.' }
        if (!('PlaytestWindow' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'PlaytestWindow.cs') -ReferencedAssemblies System.Drawing }
        Start-Sleep -Milliseconds 200
        [PlaytestWindow]::MoveToWorkAreaOrigin($game)
        if ($Controller -eq 'Vision') {
            & (Join-Path $PSScriptRoot 'Invoke-LocalVision.ps1') -Game $game -Plan $VisionPlan -Realm $Realm -ReportDir $reportDir
            Write-Event 'completed' $visionRoute.name
            return
        }
        & (Join-Path $PSScriptRoot 'Invoke-PlaytestAgent.ps1') -Game $game -Checks $checks -ReportDir $reportDir -MaxDecisions $MaxDecisions
        Write-Event 'completed' "$($checks.Count) agent-observed checkpoints"
        return
    }
    foreach ($check in $checks) {
        if ($game.HasExited) { throw "Client exited before checkpoint: $check" }
        Write-Host $check
        $answer = Read-Host 'Press Enter when verified in game, or describe what failed'
        if ($game.HasExited) { throw "Client exited at checkpoint: $check" }
        if ($answer) { throw "$check -- $answer" }
        Write-Event 'operator-verified' $check
    }
    Write-Event 'completed' "$($checks.Count) checkpoints"
} catch {
    Write-Event 'failed' $_.Exception.Message
    throw
}
