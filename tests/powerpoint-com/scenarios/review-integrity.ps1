# Scenario: partial drawings, mixed text formatting and editable slide exports across presentation windows.
param($S)
Import-IskNativeChecks
$deck = $S.App.ActivePresentation
$first = $S.Slide
[InventaSketch.AddIn.Tests.PowerPointReviewChecks]::NativeDrawing($first)
Assert-Isk $S $true 'a failed render discards its partial groups and preserves the preceding drawing, object tags and opacity'
[InventaSketch.AddIn.Tests.PowerPointReviewChecks]::DecimalFormatting($S.Window)
Assert-Isk $S $true 'changing a decimal separator preserves character formatting and nested model text'

$name = $S.AddIn.Insert('elec.resistor')
$keep = $first.Shapes.Item($name)
$keepId = $keep.Tags.Item('ISK_ID')
$dropSlide = $deck.Slides.Add(2, 12)
$S.Window.View.GotoSlide(2)
$secondName = $S.AddIn.Insert('elec.resistor')
$dropId = $dropSlide.Shapes.Item($secondName).Tags.Item('ISK_ID')
Assert-Isk $S ($keepId -and $dropId -and $keepId -ne $dropId) 'the fixture contains two independent editable models'
$deck.Tags.Add("ISK_M_$keepId", 'OUTDATED-FINANCIAL-DATA')
$deck.Tags.Add("ISK_M_$dropId", 'EXCLUDED-SLIDE-DATA')
$deck.Tags.Add("ISK_M_${dropId}_2", 'EXCLUDED-TAIL')
$deck.Tags.Add("ISK_M_${dropId}_N", '2')
$deck.Tags.Add('CUSTOM-DECK-TAG', 'PRESERVE')
$webPart = $first.Shapes.AddTextbox(1, 5, 5, 10, 10)
$webPart.Name = 'ISK:elec.resistor:webonly#1'
$webPayload = [InventaSketch.AddIn.Tests.PowerPointReviewChecks]::LegacyWebPayload()
$deck.Tags.Add('ISK_M_WEBONLY', $webPayload)
$out = (Resolve-Path $S.OutDir).Path
$original = Join-Path $out 'source.pptx'
$deck.SaveAs($original, 24)
$other = $S.App.Presentations.Add(-1)
[void]$other.Slides.Add(1, 12)
[InventaSketch.AddIn.Tests.PowerPointReviewChecks]::ExportSelectedSlide($deck, $first.SlideID, $out)
$path = Join-Path $out 'selected.pptx'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($path)
try {
    $meta = foreach ($entry in $archive.Entries | Where-Object { $_.FullName -eq 'docProps/custom.xml' -or $_.FullName -like 'ppt/tags/*.xml' }) {
        $reader = [IO.StreamReader]::new($entry.Open())
        try { $reader.ReadToEnd() } finally { $reader.Dispose() }
    }
    $stored = $meta -join "`n"
    Assert-Isk $S ($stored -match [regex]::Escape("ISK_MODEL_$keepId") -and $stored -notmatch [regex]::Escape($dropId)) 'the saved PPTX contains only the selected native model in its stored metadata'
    Assert-Isk $S ($stored.Contains($webPayload) -and $stored -notmatch 'OUTDATED-FINANCIAL-DATA|EXCLUDED-TAIL|EXCLUDED-SLIDE-DATA') 'the saved PPTX keeps the live web-only model and drops stale and excluded payloads'
} finally { $archive.Dispose() }
$selected = $S.App.Presentations.Open($path, -1, 0, -1)
try {
    Assert-Isk $S ($selected.Slides.Count -eq 1 -and $selected.Slides.Item(1).SlideID -eq $first.SlideID) 'export uses the selected source presentation and physical slide'
    [InventaSketch.AddIn.Tests.PowerPointReviewChecks]::CheckExportedWebPayload($selected.Tags.Item('ISK_M_WEBONLY'))
    Assert-Isk $S ($selected.Tags.Item('CUSTOM-DECK-TAG') -eq 'PRESERVE' -and $selected.Tags.Item('ISK_M_WEBONLY') -ceq $webPayload) 'unrelated tags and the editable web-only model survive export'
    Assert-Isk $S ($selected.Tags.Item("ISK_M_$keepId") -and $selected.Tags.Item("ISK_M_$keepId") -ne 'OUTDATED-FINANCIAL-DATA') 'the retained native drawing no longer exposes the old web payload'
    Assert-Isk $S (-not $selected.Tags.Item("ISK_M_$dropId") -and -not $selected.Tags.Item("ISK_M_${dropId}_2")) 'excluded slide models and their tag chunks are absent'
    Assert-Isk $S ($deck.Slides.Count -eq 2 -and $deck.Tags.Item("ISK_M_$dropId")) 'export preserves the original deck'
} finally { $selected.Close() }
$first.MoveTo(2)
$other.Windows.Item(1).Activate()
[InventaSketch.AddIn.Tests.PowerPointReviewChecks]::ReturnToFinding($deck.Windows.Item(1), $first.SlideID, $keep.Id)
Assert-Isk $S ($S.App.ActivePresentation.FullName -eq $deck.FullName -and $S.Window.View.Slide.SlideIndex -eq 2 -and $S.Window.Selection.ShapeRange.Item(1).Id -eq $keep.Id) 'a compatibility finding returns to its original window, reordered slide and physical shape'
