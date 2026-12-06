param([Parameter(Mandatory = $true)][string]$Path)
$ErrorActionPreference = 'Stop'

# NifSkope build/docsys/kfmxml/kfm.xml: Kfm, Animation, Transition, IntermediateAnim.
# These two fixture versions share the same animation layout in the schema.
$file = Get-Item -LiteralPath $Path
$reader = [IO.BinaryReader]::new($file.OpenRead())
function Read-Count([int]$minimumBytes) {
    $count = $reader.ReadInt32()
    if ($count -lt 0 -or [long]$count * $minimumBytes -gt ($file.Length - $reader.BaseStream.Position)) {
        throw "Invalid KFM count in $($file.Name) at $($reader.BaseStream.Position - 4)"
    }
    return $count
}
function Read-SizedString {
    $length = Read-Count 1
    return [Text.Encoding]::ASCII.GetString($reader.ReadBytes($length))
}
try {
    $headers = @(";Gamebryo KFM File Version 2.0.0.0b`n", ";Gamebryo KFM File Version 2.2.0.0b`n")
    $header = [Text.Encoding]::ASCII.GetString($reader.ReadBytes($headers[0].Length))
    if ($header -cnotin $headers -or $reader.ReadByte() -ne 1) {
        throw "Unsupported KFM header in $($file.Name)"
    }
    $model = Read-SizedString
    $root = Read-SizedString
    $null = $reader.ReadBytes(16) # Two integers and two floats.
    $animations = Read-Count 16
    $events = for ($i = 0; $i -lt $animations; $i++) {
        $offset = $reader.BaseStream.Position
        $eventCode = $reader.ReadInt32()
        $keyframes = Read-SizedString
        $index = $reader.ReadInt32()
        $transitions = Read-Count 8
        for ($j = 0; $j -lt $transitions; $j++) {
            $null = $reader.ReadInt32() # Target animation.
            if ($reader.ReadInt32() -eq 5) { continue }
            $null = $reader.ReadSingle()
            $intermediate = Read-Count 8
            for ($k = 0; $k -lt $intermediate; $k++) {
                $null = $reader.ReadInt32()
                $null = Read-SizedString
            }
            if ($reader.ReadInt32() -ne 0) { throw "Unsupported text-key pairs at $offset in $($file.Name)" }
        }
        [pscustomobject]@{ Model = $model; Root = $root; EventCode = $eventCode; Keyframes = $keyframes; Index = $index; Offset = $offset }
    }
    $null = $reader.ReadInt32() # Kfm.Unknown Int 3
    if ($reader.BaseStream.Position -ne $file.Length) { throw "Trailing data in $($file.Name)" }
    $events
} finally {
    $reader.Dispose()
}
