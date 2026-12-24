# Scenario: two-part connections in PowerPoint, including releasing an oriented mounting face.
param($S)
$addin=$S.AddIn
function Arm($name) {
    $S.Slide.Shapes.Item($name).Select()
    Start-Sleep -Milliseconds 900
}
function LockBadge($name) {
    Arm $name
    $raw=$addin.Handles()
    if ($raw -notmatch 'lock:\d+@(-?\d+),(-?\d+)') {throw "No lock badge for $name ($raw)"}
    @([int]$Matches[1],[int]$Matches[2])
}
foreach ($pair in @(
    @('robot.arm.articulated','port:mount.flange:robot.gripper.parallel'),
    @('machines.emachine.stick','ins:mech.shaft.line')
)) {
    try {
        $slide=$S.App.ActivePresentation.Slides.Add($S.App.ActivePresentation.Slides.Count+1,12)
        $S.Window.View.GotoSlide($slide.SlideIndex);$S.Slide=$slide
        $owner=$addin.Insert($pair[0]); Arm $owner
        if (!$addin.Command($pair[1])) {throw "Dock command failed: $($pair[1])"}
        Start-Sleep 2
        $partner=@(Get-IskShapes $S | Where-Object Name -ne $owner)[0].Name
        $before=$slide.Shapes.Item($partner).Top
        Arm $owner
        $slide.Shapes.Item($owner).IncrementTop(18); Start-Sleep 2
        Assert-Isk $S ([Math]::Abs($slide.Shapes.Item($partner).Top-$before-18) -lt 1) "$owner carries $partner"
        $before=$slide.Shapes.Item($owner).Width
        $slide.Shapes.Item($owner).ScaleWidth(1.18,0,0); Start-Sleep 2
        $badge=LockBadge $owner
        Assert-Isk $S ($slide.Shapes.Item($owner).Width -gt $before*1.1) "$owner resized with contact intact"
        Invoke-IskClick $badge[0] $badge[1] 850
        $model=Get-IskModel ($slide.Shapes.Item($owner))
        Assert-Isk $S ($model -match '"released":\s*\[\s*"') "$owner released"
        $before=$slide.Shapes.Item($partner).Top
        Arm $owner
        $slide.Shapes.Item($owner).IncrementTop(20); Start-Sleep 2
        Assert-Isk $S ([Math]::Abs($slide.Shapes.Item($partner).Top-$before) -lt 1) "$partner stays after release"
    } catch { Assert-Isk $S $false "$($pair[0]): $($_.Exception.Message)" }
}
