# Scenario: physical selection, axial and radial drags of meshed schematic gears and a sliding carrier.
param($S)
$addin = $S.AddIn
function Select-Part($name) {
    $S.Slide.Shapes.Item($name).Select()
    Start-Sleep -Milliseconds 1200
}
function Bounds($name) {
    $shape = $S.Slide.Shapes.Item($name)
    @{ X=$shape.Left+$shape.Width/2; Y=$shape.Top+$shape.Height/2; W=$shape.Width; H=$shape.Height }
}
function Drag-Body($name, $dx, $dy) {
    Select-Part $name
    $r = Get-IskRect $S $name
    Invoke-IskDrag -From @($r.CX,($r.CY + $r.H * 0.12)) -To @(($r.CX+$dx),($r.CY+$r.H * 0.12+$dy))
}
function Dock($owner,$port) {
    Select-Part $owner
    $prev = @(Get-IskShapes $S | ForEach-Object Name)
    if (!$addin.Command("port:${port}:mech.spur.stick")) { throw "Unavailable port $port" }
    Start-Sleep 2
    $new = @(Get-IskShapes $S | Where-Object { $prev -notcontains $_.Name })
    if ($new.Count -ne 1) { throw "Expected a single new gear at $port" }
    $new[0].Name
}
function HasLock($name) {
    Select-Part $name
    ($addin.Handles() -match 'lock:')
}
$a=$addin.Insert('mech.spur.stick')
$b=Dock $a 'mesh.down'
Assert-Isk $S (HasLock $b) 'meshing gears show a lock'
$one=Bounds $a; $two=Bounds $b
$S.Window.Selection.Unselect(); Start-Sleep 1
$r=Get-IskRect $S $b
Invoke-IskClick $r.CX $r.CY 1200
Move-IskMouse ($r.CX+100) ($r.CY+65); Start-Sleep 1
$now=Bounds $b
Assert-Isk $S ([math]::Abs($now.X-$two.X)+[math]::Abs($now.Y-$two.Y) -lt 0.5) 'a selected gear stays at its position on hover'
Drag-Body $b 50 0
$now=Bounds $b; $mate=Bounds $a
Assert-Isk $S ([math]::Abs($now.X-$two.X)+[math]::Abs($mate.X-$one.X) -lt 1) 'axial drag moves neither meshed gear'
foreach ($dy in 30,-20) {
    $start=Bounds $b
    Drag-Body $b 28 $dy
    $now=Bounds $b; $mate=Bounds $a
    Write-IskInfo ("radial drag {0}: centres {1:N2},{2:N2} / {3:N2},{4:N2}; heights {5:N2}/{6:N2} pt" -f $dy,$mate.X,$mate.Y,$now.X,$now.Y,$mate.H,$now.H)
    Assert-Isk $S (($now.H-$start.H)*[Math]::Sign($dy) -gt 1 -and [math]::Abs($mate.H/$one.H-$now.H/$two.H) -lt 0.03) 'diameters change together with shaft spacing'
    Assert-Isk $S ([math]::Abs($now.X-$mate.X) -lt 1 -and (HasLock $b)) 'gears remain in the mesh plane with a lock'
}
Save-IskShot $S 'gear-lock'
$S.Window.Selection.Unselect()
foreach ($shape in @($S.Slide.Shapes)) { $shape.Delete() }
$c=$addin.Insert('mech.carrier.stick')
$p=Dock $c 'pin0'
Assert-Isk $S (HasLock $c) 'planet is coupled to the carrier pin'
$before=Bounds $c; $planet=Bounds $p
$r=Get-IskRect $S $c
Drag-Body $c ([Math]::Max(8,[int]($r.W*0.18))) 0
$now=Bounds $c; $fixed=Bounds $p
Write-IskInfo ("carrier moved {0:N2} pt; planet moved {1:N2} pt" -f ($now.X-$before.X),($fixed.X-$planet.X))
Assert-Isk $S ([math]::Abs($now.X-$before.X) -gt 1 -and [math]::Abs($fixed.X-$planet.X) -lt 1 -and (HasLock $c)) 'carrier slides axially relative to the coupled gear'
foreach ($factor in 1.3,0.85) {
    Select-Part $c
    $before=Bounds $c
    $shape=$S.Slide.Shapes.Item($c)
    $shape.LockAspectRatio=0
    $shape.Width=$before.W*$factor
    Start-Sleep 2
    $now=Bounds $c
    Assert-Isk $S ([math]::Abs($now.W-$before.W*$factor) -lt 1 -and (HasLock $c)) 'carrier changes width and retains the pin lock'
}
Save-IskShot $S 'carrier-lock'
