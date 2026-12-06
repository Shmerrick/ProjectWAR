[CmdletBinding(SupportsShouldProcess)]
param(
    [ValidateSet('Full', 'Dungeons')]
    [string]$Suite = 'Full',
    [ValidatePattern('^(?:[01][0-9]|2[0-3]):[0-5][0-9]$')]
    [string]$At = '19:00'
)
$ErrorActionPreference = 'Stop'
$runner = (Get-Item -LiteralPath (Join-Path $PSScriptRoot 'Invoke-AllValidation.ps1')).FullName
$reportRoot = Join-Path $env:LOCALAPPDATA 'ProjectWAR/TestReports'
$name = "ProjectWAR-$Suite-Tests"
$exe = Join-Path $env:SystemRoot 'System32/WindowsPowerShell/v1.0/powershell.exe'
$arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$runner`" -Build -Suite $Suite -ReportRoot `"$reportRoot`""
if ($PSCmdlet.ShouldProcess($name, "Register daily $At local game tests for the signed-in account")) {
    $action = New-ScheduledTaskAction -Execute $exe -Argument $arguments -WorkingDirectory (Split-Path $runner)
    $trigger = New-ScheduledTaskTrigger -Daily -At ([datetime]::Today.Add([timespan]::ParseExact($At,'hh\:mm',$null)))
    $settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 2)
    $user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
    Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Force
}
