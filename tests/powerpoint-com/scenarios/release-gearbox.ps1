# Scenario: build the two-shaft reference sketch from default parts, verify the two gear pairs and four bearings, then switch the gear views.
param($S)
$addin = $S.AddIn

function PutItem([string]$item, [double]$cx, [double]$cy) {
    $name = $addin.Insert($item)
    $shape = $S.Slide.Shapes.Item($name)
    $shape.Left = $cx - $shape.Width / 2
    $shape.Top = $cy - $shape.Height / 2
    $S.Window.Selection.Unselect()
    return $name
}
function Dock([string]$owner, [string]$port, [string]$item, [string]$pattern) {
    $before = @(Get-IskShapes $S $pattern | ForEach-Object { $_.Name })
    $S.Slide.Shapes.Item($owner).Select()
    Start-Sleep -Milliseconds 350
    if (-not $addin.Command("port:${port}:$item")) { throw "Could not dock $item at $port on $owner." }
    $until = [DateTime]::UtcNow.AddSeconds(4)
    do {
        Start-Sleep -Milliseconds 100
        $added = @(Get-IskShapes $S $pattern | Where-Object { $before -notcontains $_.Name })
    } until ($added.Count -gt 0 -or [DateTime]::UtcNow -ge $until)
    if ($added.Count -ne 1) { throw "Expected one new $item at $port on $owner, found $($added.Count)." }
    return $added[0].Name
}

# All numeric coordinates place graphics on the slide. The parts keep their library parameters.
$timer = [Diagnostics.Stopwatch]::StartNew()
$first = PutItem 'mech.spur.stick' 280 135
$second = Dock $first 'mesh.down' 'mech.spur.stick' 'ISK:mech.gear.spur:*'
$upper = Dock $first 'hub' 'mech.shaft.line' 'ISK:mech.shaft:*'
$lower = Dock $second 'hub' 'mech.shaft.line' 'ISK:mech.shaft:*'
$shaft = $S.Slide.Shapes.Item($upper)
$third = PutItem 'mech.spur.stick' ($shaft.Left + $shaft.Width * 0.75) ($shaft.Top + $shaft.Height / 2)
$fourth = Dock $third 'mesh.down' 'mech.spur.stick' 'ISK:mech.gear.spur:*'
foreach ($owner in @($upper, $lower)) {
    foreach ($end in 'start', 'end') {
        Dock $owner "axis0.$end" 'mech.bearing.ball.stick' 'ISK:mech.bearing.ball:*' | Out-Null
    }
}
PutItem 'mech.arrow.powerflow.u' 480 165 | Out-Null
foreach ($entry in @(@('Input', 100), @('Output', 210))) {
    $label = $S.Slide.Shapes.AddTextbox(1, 80, [double]$entry[1], 75, 20)
    $label.TextFrame.TextRange.Text = $entry[0]
}
$timer.Stop()
Assert-Isk $S ($timer.Elapsed.TotalSeconds -lt 60) ('the reference sketch takes {0:N1} s of scripted interaction (limit 60 s)' -f $timer.Elapsed.TotalSeconds)

$shaftUnits = @(Get-IskShapes $S 'ISK:mech.shaft:*')
$gearUnits = @(Get-IskShapes $S 'ISK:mech.gear.spur:*')
$bearings = @(Get-IskShapes $S 'ISK:mech.bearing.ball:*')
Assert-Isk $S ($shaftUnits.Count -eq 2 -and $gearUnits.Count -eq 4 -and $bearings.Count -eq 4) 'the drawing has two shafts, four gears and four bearings'
foreach ($axis in $shaftUnits) {
    $cy = $axis.Top + $axis.Height / 2
    $onAxis = @($gearUnits | Where-Object { [Math]::Abs($_.Top + $_.Height / 2 - $cy) -lt 1.5 })
    $atEnds = @($bearings | Where-Object { [Math]::Abs($_.Top + $_.Height / 2 - $cy) -lt 1.5 })
    Assert-Isk $S ($onAxis.Count -eq 2 -and $atEnds.Count -eq 2) "two gears and two bearings sit on $($axis.Name)"
}
foreach ($pair in @(@($first, $second), @($third, $fourth))) {
    $a = $S.Slide.Shapes.Item($pair[0]); $b = $S.Slide.Shapes.Item($pair[1])
    $dx = [Math]::Abs(($a.Left + $a.Width / 2) - ($b.Left + $b.Width / 2))
    $gap = [Math]::Abs(($a.Top + $a.Height) - $b.Top)
    Assert-Isk $S ($dx -lt 1.5 -and $gap -lt 1.5) 'the gear pair shares a plane and touches at its pitch lines'
}
Save-IskShot $S 'schematic'
$S.Slide.Shapes.Range([string[]]@($first, $second, $third, $fourth)).Select()
$bar = Wait-IskBarIds $S { param($ids) $ids -contains 'mview:side' }
Assert-Isk $S ($bar -contains 'mview:side') 'the selection offers a conventional side view'
$addin.Command('mview:side') | Out-Null
$until = [DateTime]::UtcNow.AddSeconds(8)
do {
    Start-Sleep -Milliseconds 250
    $side = @(Get-IskShapes $S 'ISK:mech.gear.spur:*' | Where-Object { (Get-IskModel $_) -match '"view"\s*:\s*"side"' })
} until ($side.Count -eq 4 -or [DateTime]::UtcNow -ge $until)
Assert-Isk $S ($side.Count -eq 4) 'all four gears keep an editable model in the conventional side view'
Save-IskShot $S 'side-view'
