param([string]$BuildRoot = (Join-Path $PSScriptRoot '../../bin/Release'))
$ErrorActionPreference = 'Stop'
$BuildRoot = (Resolve-Path -LiteralPath $BuildRoot).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$output = Join-Path $BuildRoot ("PublicQuestDataChecks-{0:N}.exe" -f [Guid]::NewGuid())
try {
    & $compiler /nologo /warnaserror+ /target:exe /platform:x64 "/out:$output" `
        "/reference:$BuildRoot/WorldServer.exe" "/reference:$BuildRoot/Common.dll" `
        "/reference:$BuildRoot/FrameWork.dll" "/reference:$BuildRoot/libs/MySql.Data.dll" `
        "/reference:$BuildRoot/BehaviourTree.dll" /reference:System.Data.dll /reference:System.Xml.dll /reference:System.Core.dll `
        (Join-Path $PSScriptRoot 'PublicQuestDataChecks.cs') (Join-Path $PSScriptRoot 'DungeonPortalChecks.cs')
    if ($LASTEXITCODE -ne 0) { throw 'PQ data check compilation failed.' }
    $audit = & (Join-Path $PSScriptRoot 'Get-DungeonReadiness.ps1') -BuildRoot $BuildRoot
    @($audit.EmptyDungeonEquipmentPoolsByCareer | ForEach-Object { "$($_.Quest)/$($_.CareerLine)/$($_.Bag)" }) | & $output
    if ($LASTEXITCODE -ne 0) { throw 'PQ data checks failed.' }
} finally {
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}
