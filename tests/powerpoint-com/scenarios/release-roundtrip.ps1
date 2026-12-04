# Scenario: copy a native resistor to another slide, save and reopen the deck, edit the copy and verify both slides after a second reopen.
param($S)
$addin = $S.AddIn
$deck = $S.App.ActivePresentation
$path = Join-Path (Resolve-Path -LiteralPath $S.OutDir).Path 'copy-roundtrip.pptx'

function ResistorOn($slide) {
    $units = @($slide.Shapes | Where-Object { (Get-IskModel $_) -match '"elec\.resistor"' })
    if ($units.Count -ne 1) { throw "Expected one editable resistor on slide $($slide.SlideIndex), found $($units.Count)." }
    $units[0]
}
function CheckCurrent([int]$page, [int]$amps) {
    $S.Window.View.GotoSlide($page)
    $shape = ResistorOn $deck.Slides.Item($page)
    $values = [string]$addin.Values($shape.Name)
    $row = $values -split "`n" | Where-Object { $_ -like 'I|*' } | Select-Object -First 1
    Write-IskInfo "slide $page current: $row"
    $fields = @($row -split '\|')
    Assert-Isk $S ($fields.Count -ge 3 -and $fields[1] -eq 'entered' -and $fields[2] -eq "$amps A") "slide $page retains its entered current of $amps A"
}

$name = $addin.Insert('elec.resistor')
Assert-Isk $S ($addin.SetValue($name, 'I', '2 A') -eq '') 'the source stores 2 A'
$source = ResistorOn $S.Slide
$source.Copy()
$copySlide = $deck.Slides.Add(2, 12)
$S.Window.View.GotoSlide(2)
$copySlide.Shapes.Paste() | Out-Null
Assert-Isk $S ($null -ne (ResistorOn $copySlide)) 'PowerPoint paste keeps the sketch payload'
$timings = [ordered]@{ Slides = 2; Resistors = 2 }
$timer = [Diagnostics.Stopwatch]::StartNew()
$deck.SaveAs($path, 24) # ppSaveAsOpenXMLPresentation
$timings.SaveAsMilliseconds = $timer.ElapsedMilliseconds
$deck.Close()
$timer.Restart()
$deck = $S.App.Presentations.Open($path, 0, 0, -1)
$timings.FirstOpenMilliseconds = $timer.ElapsedMilliseconds
CheckCurrent 1 2
CheckCurrent 2 2
$copy = ResistorOn $deck.Slides.Item(2)
Assert-Isk $S ($addin.SetValue($copy.Name, 'I', '3 A') -eq '') 'the reopened copy accepts a value edit'
$timer.Restart()
$deck.Save()
$timings.SaveMilliseconds = $timer.ElapsedMilliseconds
$deck.Close()
$stored = @(& (Join-Path $PSScriptRoot '..\Read-IskResistorCopies.ps1') -Path $path)
Assert-Isk $S ($stored.Count -eq 2 -and $stored[0].Mirror -ne $stored[1].Mirror) 'the saved copies have distinct document mirror keys'
foreach ($item in $stored) {
    $expected = if ($item.Slide -eq 1) { '2 A' } else { '3 A' }
    $invalid = @($item.SegmentLengths | Where-Object { $_ -lt 1 -or $_ -gt 255 })
    Assert-Isk $S ($item.SegmentLengths.Count -gt 0 -and $invalid.Count -eq 0) "OOXML slide $($item.Slide) model segments are 1 to 255 characters ($($item.SegmentLengths -join ', '))"
    Assert-Isk $S ($item.Current -eq $expected) "OOXML slide $($item.Slide) stores $expected in its own resistor"
}
$timer.Restart()
$deck = $S.App.Presentations.Open($path, 0, 0, -1)
$timings.SecondOpenMilliseconds = $timer.ElapsedMilliseconds
$timings | ConvertTo-Json | Set-Content -Encoding utf8 (Join-Path $S.OutDir 'copy-timings.json')
Write-IskInfo ("native file operations: " + ($timings | ConvertTo-Json -Compress))
CheckCurrent 1 2
CheckCurrent 2 3
Save-IskShot $S 'edited-copy'
