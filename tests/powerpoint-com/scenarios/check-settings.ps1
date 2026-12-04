# Scenario (Calc 6), ASCII only: a resistor above its rated power shows the plausibility warning in its value card with
# rule and source; "Mute" hides it for the presentation; a unit preference (power in kW) changes how values are shown.
param($S)
$addin = $S.AddIn
[void]$addin.SetValueLevel('explore')
$S.Window.Selection.Unselect()
$name = $addin.Insert('elec.resistor'); Start-Sleep 1
function Get-Res { @(Get-IskShapes $S 'ISK:elec.resistor*')[0] }
[void]$addin.SetValue((Get-Res).Name, 'U', '230 V'); Start-Sleep 1
[void]$addin.SetValue((Get-Res).Name, 'R', '100'); Start-Sleep 1
# The rating as a parameter (prated), set with the parameter command of the bar/pie.
(Get-Res).Select(); Start-Sleep 2
[void]$addin.Command('param:prated:0.25 W'); Start-Sleep 2
$checks = [string]$addin.Checks((Get-Res).Name)
Write-IskInfo ("checks: $checks")
Assert-Isk $S ($checks -match 'elec\.r\.power') 'the value card lists the power warning'
Assert-Isk $S ($checks -match '\[S7\]') 'the warning names its source'
(Get-Res).Select(); Start-Sleep 2
Assert-Isk $S ([string]$addin.ValueBadge() -eq 'conflict') 'the element shows the warning badge'
Assert-Isk $S ($addin.MuteCheck('elec.r.power', $true)) 'the check can be muted'
Start-Sleep 1
Assert-Isk $S (-not (([string]$addin.Checks((Get-Res).Name)) -match 'elec\.r\.power')) 'a muted check is not listed'
$v0 = [string]$addin.Values((Get-Res).Name)
Assert-Isk $S ($addin.SetUnitPreference('power', 'kW')) 'power can be shown in kW'
Start-Sleep 1
$v1 = [string]$addin.Values((Get-Res).Name)
Write-IskInfo ("values: $v0 -> $v1")
Assert-Isk $S ($v1 -match 'kW') 'the power is shown in kW'
[void]$addin.SetUnitPreference('power', '')
[void]$addin.MuteCheck('elec.r.power', $false)
$sources = [string]$addin.ValueSources((Get-Res).Name)
Assert-Isk $S ($sources -match 'S[0-9]+' -and $sources -match '=') 'the sources pane contains an equation and its reference'
$pres = $S.App.ActivePresentation
$key = 'elec.cable.drop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Read-SavedLimit([string]$state) {
    $saved = Join-Path (Resolve-Path -LiteralPath $S.OutDir).Path ("threshold-" + $state + ".pptx")
    $pres.SaveCopyAs($saved, 24)
    $archive = [IO.Compression.ZipFile]::OpenRead($saved)
    try {
        $entry = $archive.GetEntry('docProps/custom.xml')
        if (!$entry) { Write-IskInfo "$state - no custom properties"; return }
        $reader = [IO.StreamReader]::new($entry.Open())
        try { [xml]$xml = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $parts = @{}
        foreach ($node in $xml.SelectNodes("//*[local-name()='property']")) {
            $name = $node.GetAttribute('name')
            if ($name -match '^ISK_CHECK_LIMITS(?:_[1-9][0-9]*)?$') { $parts[$name] = $node.InnerText }
        }
        if (!$parts.ContainsKey('ISK_CHECK_LIMITS')) { Write-IskInfo "$state - no ISK_CHECK_LIMITS"; return }
        $raw = $parts['ISK_CHECK_LIMITS']
        for ($i = 1; $parts.ContainsKey("ISK_CHECK_LIMITS_$i"); $i++) { $raw += $parts["ISK_CHECK_LIMITS_$i"] }
        Write-IskInfo ("$state - saved ISK_CHECK_LIMITS = " + $raw)
        $entry = ($raw | ConvertFrom-Json).PSObject.Properties[$key]
        if ($entry) { $entry.Value.max }
    } finally { $archive.Dispose() }
}
[void](Read-SavedLimit 'initial')
Assert-Isk $S ($addin.SetCheckThreshold($key, '', '4,5')) 'an optional threshold accepts a decimal comma before there is a finding'
Assert-Isk $S ((Read-SavedLimit 'applied') -eq 4.5) 'the saved PPTX stores the 4.5 percent cable limit'
$S.App.CommandBars.ExecuteMso('Undo'); Start-Sleep 1
Assert-Isk $S ($null -eq (Read-SavedLimit 'undo')) 'one undo restores the original limits in the PPTX'
$S.App.CommandBars.ExecuteMso('Redo'); Start-Sleep 1
Assert-Isk $S ((Read-SavedLimit 'redo') -eq 4.5) 'redo restores the custom limit in the PPTX'
Assert-Isk $S ($addin.SetCheckThreshold($key, '', '')) 'the custom threshold can be reset'
Assert-Isk $S ($null -eq (Read-SavedLimit 'reset')) 'restore defaults clears the optional limit in the PPTX'
[void]$addin.SetValueLevel('quick')
