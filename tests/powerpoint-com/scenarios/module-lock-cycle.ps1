# Scenario: one connection cycle per module with real lock clicks; without a cable port a line docks on the box anchor.
param($S)
$addin=$S.AddIn
$catalog=@($addin.LibraryCatalog() -split "`n" | ForEach-Object {
    $v=$_.Trim() -split "`t"; [pscustomobject]@{Id=$v[0];Type=$v[2];Module=$v[3]}
})
$cases=[ordered]@{energy='energy.pv.string';electrical='elec.resistor';fluid='fluid.accumulator';
    process='process.column';'building-services'='bs.san.basin';switchgear='sw.bus.power';machines='machines.drive.battery';
    architecture='arch.door.single';diagrams='diag.activity.action';annotation='ann.flow.process';automotive='auto.hmi.hud';
    maps='map.poi';math='math.axes.polar';kinematics='kin.cam.disc';optics='optics.detector.camera';charts='chart.line';
    patent='patent.shading';robotics='robot.arm.articulated';basic='basic.rect'}
function Obj($name) {
    $doc=(Get-IskModel ($S.Slide.Shapes.Item($name))) | ConvertFrom-Json
    @($doc.objects.PSObject.Properties)[0].Value
}
function Select-Unit($name) {
    $S.Slide.Shapes.Item($name).Select()
    Start-Sleep -Milliseconds 550
}
function Toggle-Contact($name) {
    Select-Unit $name
    # The badge comes with the redraw after the selection; on a busy computer that takes longer than the pause above.
    $wait = [Diagnostics.Stopwatch]::StartNew()
    while (($handles = $addin.Handles()) -notmatch 'lock:\d+@(-?\d+),(-?\d+)') {
        if ($wait.Elapsed.TotalSeconds -gt 10) { throw "No lock badge on $name within 10 s; handles: $handles" }
        Start-Sleep -Milliseconds 100
    }
    if ($wait.ElapsedMilliseconds -gt 300) { Write-Host "  lock badge on $name after another $($wait.ElapsedMilliseconds) ms" }
    Invoke-IskClick ([int]$Matches[1]) ([int]$Matches[2]) 700
}
function Distance($a,$b) { [math]::Sqrt(($a.x-$b.x)*($a.x-$b.x)+($a.y-$b.y)*($a.y-$b.y)) }
$rows=@()
foreach($module in $cases.Keys) {
    if ($env:ISK_TEST_MODULES -and $module -notin ($env:ISK_TEST_MODULES -split ',')) {continue}
    $item=$null; $line=$null; $port=$null
    try {
        $slide=$S.App.ActivePresentation.Slides.Add($S.App.ActivePresentation.Slides.Count+1,12)
        $S.Window.View.GotoSlide($slide.SlideIndex)
        $S.Slide=$slide
        $item=$catalog | Where-Object { $_.Module -eq $module -and ($_.Type -eq $cases[$module] -or $_.Id -eq $cases[$module]) } | Select-Object -First 1
        if (!$item) { throw "Missing library item $($cases[$module])" }
        $owner=$addin.Insert($item.Id)
        Select-Unit $owner
        $port=$addin.BuildPorts($owner) -split "`n" | Where-Object { $_ -match '\|Connect\|.+' } | Select-Object -First 1
        if ($port) {
            $parts=$port.Trim() -split '\|'; $wire=($parts[2] -split ',')[0]
            if (!$addin.Command("port:$($parts[0]):$wire")) {throw "Failed to dock $wire"}
            Start-Sleep -Milliseconds 800
            $line=@(Get-IskShapes $S | Where-Object Name -ne $owner)[0].Name
        } else {
            $line=$addin.Insert('ann.line')
            $o=Obj $owner; $l=Obj $line
            $S.Window.Selection.Unselect()
            $shape=$slide.Shapes.Item($line)
            $shape.IncrementLeft(($o.transform.x + $o.size.w/2 - $l.points[0].x)*72/25.4)
            $shape.IncrementTop(($o.transform.y - $l.points[0].y)*72/25.4)
            Toggle-Contact $owner
        }
        $l=Obj $line
        $idx=-1
        for($i=0;$i -lt @($l.attach).Count;$i++) {if ($l.attach[$i].objectId -eq (Obj $owner).id) {$idx=$i; break}}
        if ($idx -lt 0) {throw "No attached endpoint on $line"}
        $initial=$l.points[$idx]
        Select-Unit $owner
        $slide.Shapes.Item($owner).IncrementLeft(18)
        Start-Sleep -Milliseconds 1500
        $moved=(Obj $line).points[$idx]
        if ([math]::Abs($moved.x-$initial.x-6.35) -gt 0.5 -or [math]::Abs($moved.y-$initial.y) -gt 0.5) {throw "Docked end did not follow 18 pt move ($($initial.x),$($initial.y) -> $($moved.x),$($moved.y))"}
        $shape=$slide.Shapes.Item($owner)
        $edge=$shape.Left*25.4/72
        $w=$shape.Width
        $shape.ScaleWidth(1.22,0,0)
        Start-Sleep -Milliseconds 1500
        $resized=Obj $line
        if ($slide.Shapes.Item($owner).Width -lt $w*1.15 -or !$resized.attach[$idx]) {throw 'Resize failed or dropped attachment'}
        $expectedX=$edge+($moved.x-$edge)*($slide.Shapes.Item($owner).Width/$w)
        if ([Math]::Abs($resized.points[$idx].x-$expectedX) -gt 0.8) {throw "Endpoint after resize differs from its attachment position: $($resized.points[$idx].x) vs $expectedX mm"}
        Toggle-Contact $owner
        $free=Obj $line
        if ($free.attach -and $free.attach[$idx]) {throw 'Lock click left endpoint attached'}
        Toggle-Contact $owner
        if (!(Obj $line).attach[$idx]) {throw 'Open lock did not reconnect the endpoint'}
        Toggle-Contact $owner
        $point=(Obj $line).points[$idx]
        Select-Unit $owner
        $slide.Shapes.Item($owner).IncrementTop(23)
        Start-Sleep -Milliseconds 1200
        if ((Distance $point (Obj $line).points[$idx]) -gt 0.3) {throw 'Released endpoint still follows'}
        $rows += [pscustomobject]@{Module=$module;Item=$item.Id;Partner=$line;Port=$port;Result='Passed'}
        Assert-Isk $S $true "$module $($item.Id) + $line : connected, moved, resized, detached and moved independently"
    } catch {
        $rows += [pscustomobject]@{Module=$module;Item=$item.Id;Partner=$line;Port=$port;Result=$_.Exception.Message}
        Assert-Isk $S $false "$module $($item.Id): $($_.Exception.Message)"
    }
}
$rows | Export-Csv (Join-Path $S.OutDir 'module-results.csv') -Encoding UTF8 -NoTypeInformation
