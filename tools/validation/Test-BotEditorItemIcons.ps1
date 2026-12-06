param([string]$BuildRoot = (Join-Path $PSScriptRoot '../../bin/Release'))
$ErrorActionPreference = 'Stop'
$BuildRoot = (Resolve-Path -LiteralPath $BuildRoot).Path
$resolver = & (Join-Path $PSScriptRoot 'Use-BuildAssemblies.ps1') -BuildRoot $BuildRoot
try {
    $assembly = [Reflection.Assembly]::LoadFrom((Join-Path $BuildRoot 'WorldServer.exe'))
    $api = $assembly.GetType('WorldServer.API.BotEditorHttpServer', $true)
    $flags = [Reflection.BindingFlags]'NonPublic, Static'
    $api.GetMethod('LoadIconData', $flags).Invoke($null, $null)
    $search = $api.GetMethod('BuildItemSearchResult', $flags)
    $item = [Activator]::CreateInstance($search.GetParameters()[0].ParameterType)

    # objects.csv:8336 and icons.xml:6253. Distinct entries can share the same model.
    $item.ModelId = 8334
    foreach ($entry in 1, 70000) {
        $item.Entry = $entry
        $result = $search.Invoke($null, @($item))
        if ($result.IconId -ne 30312) { throw "Entry $entry returned icon $($result.IconId) for model 8334." }
    }
    $item.ModelId = [uint32]::MaxValue
    if ($search.Invoke($null, @($item)).IconId -ne 0) { throw 'Unknown model returned an icon.' }
    Write-Output 'PASS: shared item model resolves to client icon 30312 and unknown model returns zero.'
} finally {
    $resolver.Dispose()
}
