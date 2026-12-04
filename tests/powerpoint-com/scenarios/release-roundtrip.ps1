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
$deck.SaveAs($path, 24) # ppSaveAsOpenXMLPresentation
$deck.Close()
$deck = $S.App.Presentations.Open($path, 0, 0, -1)
CheckCurrent 1 2
CheckCurrent 2 2
$copy = ResistorOn $deck.Slides.Item(2)
Assert-Isk $S ($addin.SetValue($copy.Name, 'I', '3 A') -eq '') 'the reopened copy accepts a value edit'
$deck.Save()
$deck.Close()
$deck = $S.App.Presentations.Open($path, 0, 0, -1)
CheckCurrent 1 2
CheckCurrent 2 3
Save-IskShot $S 'edited-copy'
