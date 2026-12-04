# Scenario: check a technical figure, switch the real ribbon to black and white, export SVG, PDF and PNG, and inspect the exported drawing.
param($S)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
$addin = $S.AddIn
$output = (Resolve-Path -LiteralPath $S.OutDir).Path
foreach ($part in @(@('ann.hatch.rect.cross', 180, 140), @('patent.numeral', 260, 110), @('mech.arrow.powerflow', 305, 160))) {
    $name = $addin.Insert($part[0])
    $shape = $S.Slide.Shapes.Item($name)
    $shape.Left = $part[1]; $shape.Top = $part[2]
    $S.Window.Selection.Unselect()
}
$checks = [string]$addin.PatentCheck('epo')
Assert-Isk $S ($checks -match '(?m)^1\|' -and $checks -notmatch '^error') 'EPO profile checks the drawing on slide one'

function InkIn($path) {
    $bitmap = [Drawing.Bitmap]::FromFile($path)
    $dark = 0; $coloured = 0
    try {
        for ($y = 0; $y -lt $bitmap.Height; $y += 2) {
            for ($x = 0; $x -lt $bitmap.Width; $x += 2) {
                $pixel = $bitmap.GetPixel($x, $y)
                if ($pixel.R -lt 90 -and $pixel.G -lt 90 -and $pixel.B -lt 90) { $dark++ }
                if ([Math]::Abs([int]$pixel.R - $pixel.G) -gt 8 -or [Math]::Abs([int]$pixel.G - $pixel.B) -gt 8) { $coloured++ }
            }
        }
    } finally { $bitmap.Dispose() }
    [pscustomobject]@{ Dark = $dark; Coloured = $coloured }
}
$before = Join-Path $output 'colour-control.png'
$S.Slide.Export($before, 'PNG', 960, 540)
Assert-Isk $S ((InkIn $before).Coloured -gt 0) 'the control export contains the coloured power-flow arrow'

Assert-Isk $S ($addin.ShowTab()) 'the InventaSketch ribbon opens'
$window = Get-Process POWERPNT | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero } | Select-Object -First 1
if (-not $window) { throw 'The PowerPoint session has no visible main window.' }
$frame = [System.Windows.Automation.AutomationElement]::FromHandle($window.MainWindowHandle)
$until = [DateTime]::UtcNow.AddSeconds(8)
do {
    Start-Sleep -Milliseconds 200
    $elements = $frame.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $toggle = $elements | Where-Object { $_.Current.Name -match '^(Black.{1,6}white|Schwarz.Wei)' -and -not $_.Current.IsOffscreen } | Select-Object -First 1
} until ($toggle -or [DateTime]::UtcNow -ge $until)
if (-not $toggle) { throw 'The Black & white ribbon toggle is not visible.' }
$bounds = $toggle.Current.BoundingRectangle
Invoke-IskClick ($bounds.X + $bounds.Width / 2) ($bounds.Y + $bounds.Height / 2) 350
$until = [DateTime]::UtcNow.AddSeconds(6)
do {
    $units = @(Get-IskShapes $S)
    $mono = @($units | Where-Object { (Get-IskModel $_) -match '"monochrome"\s*:\s*true' })
    if ($mono.Count -eq 3) { break }
    Start-Sleep -Milliseconds 200
} while ([DateTime]::UtcNow -lt $until)
Assert-Isk $S ($mono.Count -eq 3) 'the ribbon updates all three semantic units'

$png = Join-Path $output 'figure.png'
$pdf = Join-Path $output 'figure.pdf'
$svg = Join-Path $output 'figure.svg'
$S.Slide.Export($png, 'PNG', 960, 540)
$ink = InkIn $png
Assert-Isk $S ($ink.Dark -gt 20 -and $ink.Coloured -eq 0) 'the PNG contains visible black ink and no coloured pixels in the sampled grid'
$S.App.ActivePresentation.SaveCopyAs($pdf, 32) # ppSaveAsPDF
$pdfBytes = [IO.File]::ReadAllBytes($pdf)
Assert-Isk $S ($pdfBytes.Length -gt 1000 -and [Text.Encoding]::ASCII.GetString($pdfBytes, 0, 5) -eq '%PDF-') 'PowerPoint produced a PDF document'
$names = [string[]]@($units | ForEach-Object { $_.Name })
$S.Slide.Shapes.Range($names).Export($svg, 6) # ppShapeFormatSVG
[xml]$drawing = Get-Content -LiteralPath $svg -Raw
$marks = $drawing.SelectNodes('//*[local-name()="path" or local-name()="line" or local-name()="rect" or local-name()="text" or local-name()="polyline"]')
Assert-Isk $S ($drawing.DocumentElement.LocalName -eq 'svg' -and $marks.Count -gt 2) 'the SVG contains multiple vector drawing primitives'
Save-IskShot $S 'monochrome-figure'
