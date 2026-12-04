# Scenario: two PowerPoint windows share slide and element IDs. Their values, level, selection and placement are independent.
param($S)
$addin = $S.AddIn
$original = $S.App.ActivePresentation
$sourceSlide = $S.Slide
$copy = $null
Add-Type -Namespace IskTest -Name WindowProbe -MemberDefinition @'
[StructLayout(LayoutKind.Sequential)] public struct Pixel { public int X; public int Y; }
[DllImport("user32.dll")] public static extern bool SetPhysicalCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern bool GetPhysicalCursorPos(out Pixel point);
[DllImport("user32.dll")] public static extern System.IntPtr WindowFromPhysicalPoint(Pixel point);
[DllImport("user32.dll")] public static extern System.IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(System.IntPtr window, out uint processId);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(System.IntPtr window, System.Text.StringBuilder name, int length);
'@

function Resistor-Row([string]$name, [string]$key) {
    [string](([string]$addin.Values($name) -split "`n") | Where-Object { $_ -like "$key|*" } | Select-Object -First 1)
}

function Click-Probe($presentation, $slide) {
    $window = $presentation.Windows.Item(1)
    $window.Activate()
    $probe = $slide.Shapes.Item('window-input-probe')
    $rect = Get-IskRect $S $probe.Name
    # ScreenRect uses physical pixels. Verify the recipient before delivering a real desktop click.
    [void] [IskTest.WindowProbe]::SetPhysicalCursorPos($rect.CX, $rect.CY)
    Start-Sleep -Milliseconds 150
    $point = New-Object 'IskTest.WindowProbe+Pixel'
    [void] [IskTest.WindowProbe]::GetPhysicalCursorPos([ref]$point)
    $target = [IskTest.WindowProbe]::WindowFromPhysicalPoint($point)
    [uint32]$targetProcess = 0; [uint32]$foregroundProcess = 0
    [void] [IskTest.WindowProbe]::GetWindowThreadProcessId($target, [ref]$targetProcess)
    [void] [IskTest.WindowProbe]::GetWindowThreadProcessId([IskTest.WindowProbe]::GetForegroundWindow(), [ref]$foregroundProcess)
    $class = New-Object Text.StringBuilder 128
    [void] [IskTest.WindowProbe]::GetClassName($target, $class, $class.Capacity)
    $hit = try { $S.Window.RangeFromPoint($rect.CX,$rect.CY).Name } catch { $_.Exception.Message }
    Write-IskInfo ("{0}: target {1},{2}; pointer {3},{4}; window {5}; PIDs target/foreground/PowerPoint {6}/{7}/{8}; PowerPoint hit '{9}'" -f $presentation.Name,$rect.CX,$rect.CY,$point.X,$point.Y,$class,$targetProcess,$foregroundProcess,$S.HostProcessId,$hit)
    if ($point.X -ne $rect.CX -or $point.Y -ne $rect.CY -or $targetProcess -ne $S.HostProcessId -or $foregroundProcess -ne $S.HostProcessId) {
        return $false
    }
    [IskTest.Native]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 100
    [IskTest.Native]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 450
    $selection = $S.Window.Selection
    $selected = if ($selection.Type -eq 2) { $selection.ShapeRange.Item(1).Name } else { "type " + $selection.Type }
    Write-IskInfo ("{0}, probe {1},{2} at {3},{4}: {5}" -f $presentation.Name,$rect.W,$rect.H,$rect.CX,$rect.CY,$selected)
    return ($selection.Type -eq 2 -and $selection.ShapeRange.Count -eq 1 -and
        $selection.ShapeRange.Item(1).Name -eq $probe.Name)
}

try {
    Assert-Isk $S ($addin.SetValueLevel('explore')) 'the original uses Explore'
    $name = $addin.Insert('elec.resistor')
    Assert-Isk $S ($addin.SetValue($name, 'U', '24 V') -eq '') 'the original stores 24 V'
    Assert-Isk $S ($addin.SetValue($name, 'I', '2 A') -eq '') 'the original stores 2 A'
    $probe = $sourceSlide.Shapes.AddShape(1, 42, 40, 62, 36)
    $probe.Name = 'window-input-probe'
    $file = Join-Path (Resolve-Path -LiteralPath $S.OutDir).Path 'second-window.pptx'
    $original.SaveCopyAs($file, 24)
    $copy = $S.App.Presentations.Open($file, 0, 0, -1)
    $copyWindow = $copy.Windows.Item(1)
    $copyWindow.Activate()
    $copySlide = $copy.Slides.Item(1)
    Write-IskInfo ("{0}, slide ID {1}; {2}, slide ID {3}" -f $original.Name,$sourceSlide.SlideID,$copy.Name,$copySlide.SlideID)
    Assert-Isk $S (($sourceSlide.SlideID -gt 0) -and ($sourceSlide.SlideID -eq $copySlide.SlideID)) 'both presentations use the same slide ID'
    Assert-Isk $S (($original.Name -ne $copy.Name) -and ($S.App.ActivePresentation.Name -eq $copy.Name)) 'the foreground document is the separately opened copy'
    Assert-Isk $S ($addin.SetValueLevel('quick')) 'the copy uses Quick sketch'
    Assert-Isk $S ($addin.SetValue($name, 'I', '4 A') -eq '') 'the copy stores 4 A independently'

    # Read immediately after activation, without retrying on a stale model or waiting for the level cache to expire.
    $original.Windows.Item(1).Activate()
    $sourceResistance = Resistor-Row $name 'R'
    Assert-Isk $S ($sourceResistance -match '^R\|derived\|12 [^|]+\|R = ') "original 12 ohms includes its Explore formula: $sourceResistance"
    $copyWindow.Activate()
    $copyResistance = Resistor-Row $name 'R'
    Assert-Isk $S ($copyResistance -match '^R\|derived\|6 [^|]+$') "copy 6 ohms has the Quick sketch row: $copyResistance"
    $original.Windows.Item(1).Activate()
    $sourceAgain = Resistor-Row $name 'R'
    Assert-Isk $S ($sourceAgain -eq $sourceResistance) 'switching back restores the original result and formula immediately'

    $countA = $sourceSlide.Shapes.Count
    $countB = $copySlide.Shapes.Count
    Assert-Isk $S (Click-Probe $original $sourceSlide) 'the ordinary native shape receives a control click before placement starts'
    $sourceSlide.Shapes.Item($name).Select()
    Assert-Isk $S ($addin.Place('elec.resistor')) 'insert-at-pointer starts in the original window'
    $copyWindow.Activate()
    Start-Sleep -Milliseconds 750 # allow the ordinary view timer to run in the new window
    Assert-Isk $S (Click-Probe $copy $copySlide) 'PowerPoint receives the first ordinary shape click in the other window'
    Assert-Isk $S (Click-Probe $original $sourceSlide) 'returning to the original leaves the placement cancelled'
    Assert-Isk $S (($sourceSlide.Shapes.Count -eq $countA) -and ($copySlide.Shapes.Count -eq $countB)) 'the abandoned placement inserts into neither presentation'
    $sourceSlide.Shapes.Item('window-input-probe').Select()
    Assert-Isk $S (-not $addin.Command('more')) 'a native PowerPoint selection has no sketch commands after the window change'
    $sourceSlide.Shapes.Item($name).Select()
    # PowerPoint can return from Shape.Select before it delivers WindowSelectionChange to the add-in.
    $deadline = (Get-Date).AddSeconds(4)
    do { $showMenu = $addin.Command('more'); if (!$showMenu) { Start-Sleep -Milliseconds 100 } } while (!$showMenu -and (Get-Date) -lt $deadline)
    do { $menu = [string]$addin.PieItems(); if (!$menu) { Start-Sleep -Milliseconds 100 } } while ($showMenu -and !$menu -and (Get-Date) -lt $deadline)
    Write-IskInfo ("radial menu command accepted: {0}; entries: {1}" -f $showMenu,($menu -split "`n").Count)
    Assert-Isk $S ($showMenu -and $menu.Length -gt 0) 'the original resistor opens its radial menu after the interrupted placement'
}
finally {
    if ($copy) { $copy.Saved = -1; $copy.Close() }
    $original.Windows.Item(1).Activate()
}
