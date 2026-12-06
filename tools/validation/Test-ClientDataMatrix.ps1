param(
    [string]$BuildRoot = (Join-Path $PSScriptRoot '../../bin/Release'),
    [string]$ExtractedRoot = 'C:/Users/Admin/Downloads/myps'
)
$ErrorActionPreference = 'Stop'
$BuildRoot = (Resolve-Path -LiteralPath $BuildRoot).Path
$resolver = & (Join-Path $PSScriptRoot 'Use-BuildAssemblies.ps1') -BuildRoot $BuildRoot
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('ProjectWAR-upgrades-' + [Guid]::NewGuid().ToString('N') + '.bin')
try {
    $assembly = [Reflection.Assembly]::LoadFrom((Join-Path $BuildRoot 'ClientDataMatrix.exe'))
    $parser = $assembly.GetType('ClientDataMatrix.Parsers.AbilityBinaryParser', $true)
    $method = $parser.GetMethod('ParseUpgradeTableExport')
    $clientFile = Join-Path $ExtractedRoot 'data/bin/upgradetableexport.bin'
    $records = $method.Invoke($null, [object[]]@([string]$clientFile))
    if ($records.Count -ne 138 -or @($records | Where-Object { $_.Items.Count -ne 20 }).Count -ne 0) {
        throw 'Expected 138 client upgrade records with 20 items each.'
    }
    # Tiny malformed files must fail before allocating from an untrusted count.
    foreach ($count in @([uint32]::MaxValue, [uint32]1)) {
        $bytes = [byte[]]([BitConverter]::GetBytes([uint32]0) + [BitConverter]::GetBytes($count))
        [IO.File]::WriteAllBytes($fixture, $bytes)
        $rejected = $false
        try { [void]$method.Invoke($null, [object[]]@([string]$fixture)) }
        catch {
            $rejected = $_.Exception.GetBaseException() -is [IO.InvalidDataException]
            if (-not $rejected) { throw }
        }
        if (-not $rejected) { throw "Malformed count $count was accepted." }
    }
    [IO.File]::WriteAllBytes($fixture, [byte[]]::new(9))
    $rejected = $false
    try { [void]$method.Invoke($null, [object[]]@([string]$fixture)) }
    catch {
        $rejected = $_.Exception.GetBaseException() -is [IO.InvalidDataException]
        if (-not $rejected) { throw }
    }
    if (-not $rejected) { throw 'Trailing data was accepted.' }
    Write-Output 'PASS: 138 client upgrade records / 2760 items; oversized counts, truncation and trailing data rejected.'

    $abilityFile = Join-Path $ExtractedRoot 'data/bin/abilityexport.bin'
    $abilities = $parser.GetMethod('ParseAbilityExport').Invoke($null, [object[]]@([string]$abilityFile))
    $componentFile = Join-Path $ExtractedRoot 'data/bin/abilitycomponentexport.bin'
    $components = $parser.GetMethod('ParseAbilityComponentExport').Invoke($null, [object[]]@([string]$componentFile))
    $raw = [IO.File]::ReadAllBytes($abilityFile)
    foreach ($index in 0..7) {
        $entry = 24857 + $index
        $offset = 2002266 + 194 * $index
        $component = 26661 + $index
        # Independent fixed-offset check of the actual client bytes, not the SQL import.
        if ([BitConverter]::ToUInt16($raw, $offset + 40) -ne $entry -or
            [BitConverter]::ToUInt16($raw, $offset + 72) -ne $component) {
            throw "Client control record $entry no longer matches the cited byte offsets."
        }
        $record = @($abilities | Where-Object AbilityId -eq $entry)
        $operation = @($components | Where-Object ComponentId -eq $component)
        if ($record.Count -ne 1 -or $record[0].ByteOffset -ne $offset -or
            $record[0].ComponentIds[1] -ne $component -or $operation.Count -ne 1 -or
            $operation[0].Operation -ne 51) {
            throw "Parsed Skaven control $entry disagrees with its client component chain."
        }
    }
    Write-Output 'PASS: all eight Skaven controls link operation-51 components in the client BIN; no runtime transformation claim.'
    # Client record offsets distinguish the ordered component slots from the unlinked SQL export.
    $bastionAbilities = @(
        @{ Entry=5066; Offset=1497336; Effect=1093; Cast=0; Cooldown=20000; Slots='5097,13825,13824,233'; Triggers='1,8,8,8' }
        @{ Entry=5068; Offset=1497724; Effect=1095; Cast=2000; Cooldown=10000; Slots='5100,5101,5095'; Triggers='1,8,1' }
        @{ Entry=5091; Offset=1501798; Effect=3245; Cast=0; Cooldown=0; Slots='5135'; Triggers='1' }
        @{ Entry=5810; Offset=1627225; Effect=3245; Cast=0; Cooldown=0; Slots='5800'; Triggers='1' }
        @{ Entry=5059; Offset=1495978; Effect=1087; Cast=0; Cooldown=15000; Slots='5138,5087,216'; Triggers='1,7,7' }
        @{ Entry=5813; Offset=1627807; Effect=3248; Cast=0; Cooldown=15000; Slots='5803,5804'; Triggers='1,5' }
        @{ Entry=5814; Offset=1628001; Effect=2027; Cast=0; Cooldown=0; Slots='5805,210'; Triggers='1,1' }
        @{ Entry=5063; Offset=1496754; Effect=1090; Cast=0; Cooldown=30000; Slots='212,5092,5093'; Triggers='1,1,3' }
        @{ Entry=5092; Offset=1501992; Effect=3236; Cast=0; Cooldown=40000; Slots='5134,13723'; Triggers='1,1' }
    )
    foreach ($expected in $bastionAbilities) {
        $spell = @($abilities | Where-Object AbilityId -eq $expected.Entry)
        if ($spell.Count -ne 1) { throw "Missing or duplicate Bastion ability $($expected.Entry)" }
        $spell = $spell[0]
        $slots = @($spell.ComponentIds | Where-Object { $_ -ne 0 })
        if ($spell.ByteOffset -ne $expected.Offset -or $spell.EffectId -ne $expected.Effect -or
            $spell.CastTime -ne $expected.Cast -or $spell.Cooldown -ne $expected.Cooldown -or
            ($slots -join ',') -ne $expected.Slots -or ($spell.Triggers[0..($slots.Count-1)] -join ',') -ne $expected.Triggers) {
            throw "Bastion ability $($expected.Entry) differs from its client export"
        }
    }
    foreach ($expected in @(
        @(5097,15,10000,2001,0), @(13825,36,0,0,0), @(13824,1,0,0,55), @(233,15,0,0,0),
        @(5100,15,45000,3000,0), @(5101,1,0,0,40), @(5095,15,45000,0,0)
        @(5135,23,0,0,0), @(5800,39,7000,0,0)
        @(5138,15,18000,4000,0), @(5087,1,0,0,130), @(216,15,0,0,0)
        @(5803,1,10000,2500,0), @(5804,23,0,0,0), @(5805,1,0,0,250), @(210,15,0,0,0)
        @(212,15,0,0,0), @(5092,1,15000,3000,480), @(5093,12,15000,0,0)
        @(5134,12,4000,0,430), @(13723,1,0,0,430)
    )) {
        $row = @($components | Where-Object ComponentId -eq $expected[0])
        if ($row.Count -ne 1 -or $row[0].Operation -ne $expected[1] -or $row[0].Duration -ne $expected[2] -or
            $row[0].Interval -ne $expected[3] -or $row[0].Radius -ne $expected[4]) {
            throw "Unexpected Bastion client component $($expected[0])"
        }
        if ($row[0].ComponentId -eq 5135 -and $row[0].Values[0] -ne 5810) {
            throw 'Slaurith Target Me must reference Slaurith Target as its applied ability.'
        }
        if ($row[0].ComponentId -eq 5804 -and $row[0].Values[0] -ne 5814) {
            throw 'Volatile Injection must reference Volatile Burst as its applied ability.'
        }
    }
    Write-Output 'PASS: Slaurith, Var''Ithrok and Thar''lgnan ability records and component chains match the client exports.'
    # ComponentVfx indexes effectvfx.csv; its list, definition and NIF IDs are distinct.
    $gameData = Join-Path $ExtractedRoot 'data/gamedata'
    $visuals = Get-Content -LiteralPath (Join-Path $gameData 'effectvfx.csv')
    $stomp = $abilities | Where-Object AbilityId -eq 5092
    if ($stomp.ComponentVfx[0] -ne 1 -or $stomp.Groups[0] -ne 1030 -or
        @($visuals -like '3236,1,1,52,Blood Stomp - Stunned,*').Count -ne 1) {
        throw 'Blood Stomp stun group or visual slot differs from the client data.'
    }
    $lists = Get-Content -LiteralPath (Join-Path $gameData 'effectlists.csv')
    $defs = Get-Content -LiteralPath (Join-Path $gameData 'effectdef.csv')
    $nifs = Get-Content -LiteralPath (Join-Path $gameData 'effectnifs.csv')
    foreach ($art in @(
        @{ Entry=5066; Slots='0,0,2,1'; List=2957; Def=2949; Nif=2722; Name='MNST_AOE_BloodPulse'; Impact=638 },
        @{ Entry=5068; Slots='1,2,0'; List=2956; Def=2948; Nif=2721; Name='MNST_AOE_BloodPool'; Impact=892 }
    )) {
        $ability = $abilities | Where-Object AbilityId -eq $art.Entry
        $count = $art.Slots.Split(',').Length
        $asset = "vfx_$($art.Name)"
        if (($ability.ComponentVfx[0..($count-1)] -join ',') -ne $art.Slots -or
            @($visuals -like "$($ability.EffectId),1,0,$($art.List),*").Count -ne 1 -or
            @($visuals -like "$($ability.EffectId),2,0,$($art.Impact),*").Count -ne 1 -or
            @($lists -like "$($art.List),$($art.Name),$($art.Def),*").Count -ne 1 -or
            @($defs -like "$($art.Def),$($art.Name),$($art.Nif),root,*").Count -ne 1 -or
            @($nifs -like "$($art.Nif),$($art.Name),$asset,*").Count -ne 1) {
            throw "Slaurith ability $($art.Entry) visual links differ from the client data"
        }
        $path = Join-Path $ExtractedRoot ('art/nifs/effects/' + $asset.ToLowerInvariant() + '.nif')
        if ((Get-Content -LiteralPath $path -TotalCount 1 -Encoding ascii) -ne 'Gamebryo File Format, Version 20.0.0.4') {
            throw "Missing Gamebryo effect asset for Slaurith ability $($art.Entry)"
        }
    }
    Write-Output 'PASS: Slaurith component visuals resolve through the client tables to the Blood Pool and Bloodpulse NIFs.'
} finally {
    if (Test-Path -LiteralPath $fixture) { Remove-Item -LiteralPath $fixture }
    $resolver.Dispose()
}
