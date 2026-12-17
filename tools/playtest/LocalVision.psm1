$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime
Add-Type -AssemblyName System.Drawing
$null = [Windows.Media.Ocr.OcrEngine,Windows.Foundation,ContentType=WindowsRuntime]
$null = [Windows.Graphics.Imaging.BitmapDecoder,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
$null = [Windows.Graphics.Imaging.SoftwareBitmap,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
$null = [Windows.Media.Ocr.OcrResult,Windows.Foundation,ContentType=WindowsRuntime]
$language = [Windows.Globalization.Language,Windows.Globalization,ContentType=WindowsRuntime]::new('en-US')
$engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage($language)
if (!$engine) { throw 'The local controller requires the English Windows OCR language pack.' }
$asTask = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.IsGenericMethod -and $_.GetGenericArguments().Count -eq 1 -and
    $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
} | Select-Object -First 1

function Wait-VisionOperation($Operation, [type]$Type) {
    $task = $asTask.MakeGenericMethod($Type).Invoke($null, @($Operation))
    return $task.GetAwaiter().GetResult()
}

function Read-VisionFrame([string]$Path, [Drawing.Bitmap]$Bitmap) {
    $file = if ($Bitmap) { [IO.MemoryStream]::new() } else { [IO.File]::OpenRead((Get-Item -LiteralPath $Path).FullName) }
    try {
        if ($Bitmap) {
            $Bitmap.Save($file, [Drawing.Imaging.ImageFormat]::Bmp)
            $file.Position = 0
        }
        $stream = [System.IO.WindowsRuntimeStreamExtensions]::AsRandomAccessStream($file)
        try {
            $decoder = Wait-VisionOperation ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
            $limit = [Windows.Media.Ocr.OcrEngine]::MaxImageDimension
            $scale = [Math]::Min(1.0, $limit / [double][Math]::Max($decoder.PixelWidth, $decoder.PixelHeight))
            $transform = [Windows.Graphics.Imaging.BitmapTransform,Windows.Graphics.Imaging,ContentType=WindowsRuntime]::new()
            $transform.ScaledWidth = [uint32][Math]::Max(1, [Math]::Floor($decoder.PixelWidth * $scale))
            $transform.ScaledHeight = [uint32][Math]::Max(1, [Math]::Floor($decoder.PixelHeight * $scale))
            $request = $decoder.GetSoftwareBitmapAsync([Windows.Graphics.Imaging.BitmapPixelFormat]::Bgra8,
                [Windows.Graphics.Imaging.BitmapAlphaMode]::Ignore, $transform,
                [Windows.Graphics.Imaging.ExifOrientationMode]::IgnoreExifOrientation,
                [Windows.Graphics.Imaging.ColorManagementMode]::DoNotColorManage)
            $softwareBitmap = Wait-VisionOperation $request ([Windows.Graphics.Imaging.SoftwareBitmap])
            try {
                $result = Wait-VisionOperation ($engine.RecognizeAsync($softwareBitmap)) ([Windows.Media.Ocr.OcrResult])
                return [pscustomobject]@{Width=$decoder.PixelWidth; Height=$decoder.PixelHeight;
                    ScaleX=$decoder.PixelWidth / [double]$softwareBitmap.PixelWidth;
                    ScaleY=$decoder.PixelHeight / [double]$softwareBitmap.PixelHeight; Lines=$result.Lines}
            } finally { $softwareBitmap.Dispose() }
        } finally { $stream.Dispose() }
    } finally { $file.Dispose() }
}

function Find-VisionText($Frame, [string]$Text, $Region) {
    # Match complete words, allowing the recognizer to split "Nordland" into "Nord land".
    $wanted = ($Text -replace '[^\p{L}\p{N}]','').ToLowerInvariant()
    $matchesFound = @()
    foreach ($line in $Frame.Lines) {
        $words = @($line.Words | ForEach-Object { $_ })
        for ($i = 0; $i -lt $words.Count; $i++) {
            $value = ''
            for ($j = $i; $j -lt $words.Count; $j++) {
                $part = ($words[$j].Text -replace '[^\p{L}\p{N}]','').ToLowerInvariant()
                if (!$part) { break }
                $value += $part
                if (!$wanted.StartsWith($value, [StringComparison]::Ordinal)) { break }
                if ($value -ne $wanted) { continue }
                $first = $words[$i].BoundingRect
                $last = $words[$j].BoundingRect
                $x = [int](($first.X + $last.X + $last.Width) * $Frame.ScaleX / 2)
                $y = [int](($first.Y + $first.Height / 2) * $Frame.ScaleY)
                if (!$Region -or ($x -ge $Region[0]*$Frame.Width -and $x -lt $Region[2]*$Frame.Width -and
                    $y -ge $Region[1]*$Frame.Height -and $y -lt $Region[3]*$Frame.Height)) {
                    $matchesFound += [pscustomobject]@{X=$x; Y=$y}
                }
                break
            }
        }
    }
    return $matchesFound
}

function Read-VisionPlan([string]$Path, [string]$Realm) {
    $plan = Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
    if (!$plan.name -or !$plan.steps -or $plan.steps.Count -gt 400) { throw 'A vision plan needs a name and 1 to 400 steps.' }
    $zone = if ($Realm -eq 'Order') { 'Nordland' } else { 'Norsca' }
    foreach ($step in $plan.steps) {
        if (([bool]$step.text -eq [bool]$step.template) -or $step.action -cnotin 'observe','click','rightClick','key','partyCommand','gmCommand') {
            throw 'Each vision step needs one target (text or template) and a supported action.'
        }
        if ($step.action -ceq 'partyCommand' -and ($step.verb -cnotin 'invite','follow','assist' -or
            $step.character -cnotmatch '\A[A-Za-z]{3,24}\z')) { throw 'Invalid party command.' }
        if ($step.action -ceq 'gmCommand' -and $step.command -cnotmatch '\A\.[a-z]{2,24}( [a-z0-9]{1,12}){0,8}\z') {
            throw 'A GM command is a dot, a lowercase command word and up to eight lowercase or numeric arguments.'
        }
        if ($step.template) {
            if (!$step.region) { throw 'Template matching requires a region.' }
            $step.template = (Get-Item -LiteralPath (Join-Path (Split-Path -Parent (Resolve-Path -LiteralPath $Path)) $step.template)).FullName
            if ($null -ne $step.maxDifference -and ($step.maxDifference -is [string] -or $step.maxDifference -is [bool] -or
                $step.maxDifference -lt 0 -or $step.maxDifference -gt 0.25)) { throw 'maxDifference must be between 0 and 0.25.' }
        } else {
            if ($step.text -isnot [string] -or $step.text -notmatch '[\p{L}\p{N}]') { throw 'Vision text must contain a letter or digit.' }
            $step.text = $step.text.Replace('{zone}', $zone)
        }
        if ($step.guard) { $step.guard = $step.guard.Replace('{zone}', $zone) }
        if ($null -ne $step.settleMs -and (($step.settleMs -isnot [int] -and $step.settleMs -isnot [long]) -or
            $step.settleMs -lt 0 -or $step.settleMs -gt 10000)) { throw 'settleMs must be 0 to 10000 milliseconds.' }
        if ($step.absent) { $step.absent = $step.absent.Replace('{zone}', $zone) }
        if ($null -ne $step.point -and ($step.action -notin 'click','rightClick' -or $step.point.Count -ne 2 -or
            @($step.point | Where-Object { $_ -is [string] -or $_ -is [bool] -or $null -eq $_ -or $_ -lt 0 -or $_ -ge 1 }).Count)) {
            throw 'point is an optional [x,y] fraction for a click, with values from 0 up to 1 (exclusive).'
        }
        if ($null -ne $step.region) {
            $box = @($step.region)
            if ($box.Count -ne 4 -or @($box | Where-Object { ($_ -isnot [decimal] -and $_ -isnot [double] -and $_ -isnot [int] -and $_ -isnot [long]) -or $_ -lt 0 -or $_ -gt 1 }).Count -or
                $box[0] -ge $box[2] -or $box[1] -ge $box[3]) { throw 'region must be [left, top, right, bottom] in fractions from 0 to 1.' }
        }
        if ($step.action -eq 'key' -and ($step.key -cnotmatch '^(W|A|S|D|Q|E|R|F|M|I|[0-9]|Tab|Space|Escape|Enter)$' -or
            ($step.milliseconds -isnot [int] -and $step.milliseconds -isnot [long]) -or
            $step.milliseconds -lt 30 -or $step.milliseconds -gt 2000)) { throw 'Invalid gameplay key or hold duration (30 to 2000 ms).' }
    }
    if ($plan.steps[-1].action -ne 'observe') { throw 'End the plan with an observable result.' }
    return $plan
}

function Save-VisionTemplate([string]$Frame, [double[]]$Region, [string]$Destination) {
    if (!('VisionTemplate' -as [type])) { Add-Type -Path "$PSScriptRoot/VisionTemplate.cs" -ReferencedAssemblies System.Drawing }
    [VisionTemplate]::Crop((Get-Item -LiteralPath $Frame).FullName,$Region,
        $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination))
}

Export-ModuleMember -Function Read-VisionFrame, Find-VisionText, Read-VisionPlan, Save-VisionTemplate
