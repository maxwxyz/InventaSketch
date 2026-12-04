# Scenario: compatibility findings identify both physical copies and ambiguous numbering leaves the slide untouched.
param($S)
Import-IskNativeChecks
[InventaSketch.AddIn.Tests.NativeNumberingChecks]::CheckNativeCopies($S.Slide, $S.App.ActivePresentation)
Assert-Isk $S $true 'the two physical shapes have distinct finding targets and ambiguous numbering preserves both native models'
