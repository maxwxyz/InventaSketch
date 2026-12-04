# Exercise native rotation and recover damaged shape metadata from an independently verified PPTX mirror.
param($S)
$ErrorActionPreference = 'Stop'
$deck = $S.App.ActivePresentation
$addin = $S.AddIn
$path = Join-Path (Resolve-Path -LiteralPath $S.OutDir).Path 'review-model-recovery.pptx'

function Read-RecoveryObject($shape, [string]$id) {
    $doc = (Get-IskModel $shape) | ConvertFrom-Json
    return $doc.objects.PSObject.Properties[$id].Value
}

function Get-RecoveryChild($container, [string]$name) {
    for ($i = 1; $i -le $container.GroupItems.Count; $i++) {
        $child = $container.GroupItems.Item($i)
        $parent = $null
        try { $parent = $child.ParentGroup } catch { Write-IskInfo ("child {0}: ParentGroup unavailable: {1}" -f $i,$_) }
        Write-IskInfo ("child {0}: name={1} type={2} tag-id={3} object={4} parent={5} shape-id={6} parent-id={7}" -f $i,
            $child.Name, $child.Type, $child.Tags.Item('ISK_ID'), $child.Tags.Item('ISK_OBJECT'), $parent.Name, $child.Id, $parent.Id)
        if ($child.Name -ceq $name) { return $child }
        if ($parent.Name -ceq $name) { return $parent }
    }
}

function Read-RecoveryGroup([string]$file) {
    $zip = [IO.Compression.ZipFile]::OpenRead($file)
    try {
        $xml = New-Object Xml.XmlDocument
        $xml.XmlResolver = $null
        $stream = $zip.GetEntry('ppt/slides/slide2.xml').Open()
        try { $xml.Load($stream) } finally { $stream.Dispose() }
        $container = $xml.SelectSingleNode("//*[local-name()='grpSp'][*[1]/*[local-name()='cNvPr' and @name='Review ordinary PowerPoint group']]")
        foreach ($name in $container.SelectNodes("./*/*[1]/*[local-name()='cNvPr']/@name")) { $name.Value }
    } finally { $zip.Dispose() }
}

function Read-RecoveryMirror([string]$file, [string[]]$ids) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($file)
    try {
        $props = New-Object Xml.XmlDocument
        $props.XmlResolver = $null
        $stream = $zip.GetEntry('docProps/custom.xml').Open()
        try { $props.Load($stream) } finally { $stream.Dispose() }
        $map = @{}
        foreach ($property in $props.DocumentElement.ChildNodes) {
            $map[$property.GetAttribute('name')] = $property.InnerText
        }
        foreach ($id in $ids) {
            $base = "ISK_MODEL_$id"
            if (!$map.ContainsKey($base) -or !$map.ContainsKey("ISK_BOUNDS_$id")) { throw "Missing mirror of $id." }
            $parts = @($map[$base])
            for ($i = 1; $map.ContainsKey("${base}_$i") -and !$map.ContainsKey("ISK_BOUNDS_${id}_$i"); $i++) {
                $parts += $map["${base}_$i"]
            }
            $raw = $parts -join ''
            if (!$raw.StartsWith('isk1:')) { throw "Unexpected stored model for $id." }
            $bytes = [IO.MemoryStream]::new([Convert]::FromBase64String($raw.Substring(5)))
            $gzip = [IO.Compression.GZipStream]::new($bytes, [IO.Compression.CompressionMode]::Decompress)
            $reader = [IO.StreamReader]::new($gzip)
            try { $model = $reader.ReadToEnd() | ConvertFrom-Json }
            finally { $reader.Dispose(); $gzip.Dispose(); $bytes.Dispose() }
            $model.objects.PSObject.Properties[$id].Value
        }
    } finally { $zip.Dispose() }
}

$firstName = $addin.Insert('elec.resistor')
$first = $deck.Slides.Item(1).Shapes.Item($firstName)
$firstId = $first.Tags.Item('ISK_ID')
$initialAngle = [double](Read-RecoveryObject $first $firstId).transform.rotation
$first.IncrementRotation(30)
Assert-Isk $S ($addin.SetValue($firstName, 'I', '3 A') -eq '') 'a natively rotated resistor accepts a value edit'
$first = $deck.Slides.Item(1).Shapes.Item($firstName)
$rotated = Read-RecoveryObject $first $firstId
$delta = (([double]$rotated.transform.rotation - $initialAngle + 540) % 360) - 180
Assert-Isk $S ([Math]::Abs($delta - 30) -lt 0.05) 'the native 30-degree rotation reaches the model on redraw'

$secondSlide = $deck.Slides.Add(2, 12)
$deck.Windows.Item(1).View.GotoSlide(2)
$secondName = $addin.Insert('elec.resistor')
Assert-Isk $S ($addin.SetValue($secondName, 'I', '4 A') -eq '') 'the second drawing stores its own current'
$second = $secondSlide.Shapes.Item($secondName)
$secondId = $second.Tags.Item('ISK_ID')
$deck.SaveAs($path, 24)
$baseline = Join-Path $S.OutDir 'review-model-baseline.pptx'
Copy-Item -LiteralPath $path -Destination $baseline
$beforeDamage = @(Read-RecoveryMirror $baseline @($firstId, $secondId))
Assert-Isk $S ($beforeDamage.Count -eq 2 -and $beforeDamage[0].params.current -eq '3 A' -and $beforeDamage[1].params.current -eq '4 A') 'both models exist in OOXML before corrupting their shape tags'

# One valid but foreign shape payload and one truncated chunk family. Neither may replace its own valid mirror.
$first.Tags.Add('ISK_ID', $secondId)
$first.Tags.Add('ISK_TYPE', 'basic.rect')
$first.Tags.Add('ISK_MODEL', $second.Tags.Item('ISK_MODEL'))
$second.Tags.Add('ISK_MODEL', 'isk1:broken')
$second.Tags.Add('ISK_MODEL_N', '2')
# Reproduce files from before the add-in recorded the physical unit on the primitives.
foreach ($leaf in $second.GroupItems) {
    foreach ($tag in @('ISK_UNIT','ISK_UNIT_MODEL','ISK_UNIT_BOUNDS')) {
        if ($leaf.Tags.Item($tag)) { $leaf.Tags.Delete($tag) }
    }
}
$decoration = $secondSlide.Shapes.AddShape(1, 10, 10, 15, 15)
$decoration.Name = 'Review plain rectangle'
$container = $secondSlide.Shapes.Range([string[]]@($secondName, $decoration.Name)).Group()
$container.Name = 'Review ordinary PowerPoint group'
Write-IskInfo ("native container type {0}, indexed children {1}" -f $container.Type, $container.GroupItems.Count)
[void](Get-RecoveryChild $container $secondName)
try { Write-IskInfo ("pre-group object reference after Group: name={0} shape-id={1} parent={2}" -f $second.Name,$second.Id,$second.ParentGroup.Name) }
catch { Write-IskInfo ("pre-group object reference after Group unavailable: {0}" -f $_) }
$thirdSlide = $deck.Slides.Add(3, 12)
$deck.Windows.Item(1).View.GotoSlide(3)
$thirdName = $addin.Insert('elec.resistor')
Assert-Isk $S ($addin.SetValue($thirdName, 'I', '5 A') -eq '') 'a new drawing stores its current before the first save'
$third = $thirdSlide.Shapes.Item($thirdName)
$thirdId = $third.Tags.Item('ISK_ID')
$singleName = $addin.Insert('basic.rect')
$single = $thirdSlide.Shapes.Item($singleName)
$singleId = $single.Tags.Item('ISK_ID')
Assert-Isk $S ($single.Type -ne 6) 'the second drawing in the new group is a single native shape'
$newGroup = $thirdSlide.Shapes.Range([string[]]@($thirdName, $singleName)).Group()
$newGroup.Name = 'New ordinary group'
$deck.Save()
$deck.Close()

$children = @(Read-RecoveryGroup $path)
Write-IskInfo ("native OOXML direct children: {0}" -f ($children -join ', '))
Assert-Isk $S ($children -ccontains $secondName -and $children -contains 'Review plain rectangle') 'the PPTX contains the original named drawing and its ordinary neighbour as separate group children'
$stored = @()
try { $stored = @(Read-RecoveryMirror $path @($firstId, $secondId)) }
catch { Write-IskInfo ("OOXML mirror read: {0}" -f $_) }
Assert-Isk $S ($stored.Count -eq 2 -and $stored[0].params.current -eq '3 A' -and $stored[1].params.current -eq '4 A') 'the saved OOXML mirrors retain both independent currents including the nested unit'
Assert-Isk $S ($stored.Count -eq 2 -and [Math]::Abs([double]$stored[0].transform.rotation - [double]$rotated.transform.rotation) -lt 0.05) 'saving the damaged tags preserves the already adopted angle'
$fresh = @(Read-RecoveryMirror $path @($thirdId, $singleId))
Assert-Isk $S ($fresh.Count -eq 2 -and $fresh[0].params.current -eq '5 A' -and $fresh[1].id -ceq $singleId) 'both new nested units reach the first saved mirror, including the single shape'
$deck = $S.App.Presentations.Open($path, 0, 0, -1)
$first = $deck.Slides.Item(1).Shapes.Item($firstName)
$container = $deck.Slides.Item(2).Shapes.Item('Review ordinary PowerPoint group')
Assert-Isk $S ($first.Tags.Item('ISK_ID') -ceq $firstId -and $first.Tags.Item('ISK_TYPE') -eq 'elec.resistor' -and
    (Read-RecoveryObject $first $firstId).params.current -eq '3 A') 'opening in PowerPoint repairs the foreign shape tags'
$deck.Windows.Item(1).View.GotoSlide(2)
$neighbour = Get-RecoveryChild $container 'Review plain rectangle'
Assert-Isk $S ($null -ne $neighbour -and !$neighbour.Tags.Item('ISK_ID')) 'the native neighbour remains in its group and has no model tags'
[void]$container.Ungroup()
$second = $deck.Slides.Item(2).Shapes.Item($secondName)
$values = [string]$addin.Values($secondName)
Assert-Isk $S ($null -ne $second -and $second.Tags.Item('ISK_ID') -ceq $secondId -and $second.Tags.Item('ISK_MODEL_N') -eq '1' -and
    (Read-RecoveryObject $second $secondId).params.current -eq '4 A' -and $values -match '4 A') 'after an explicit native ungroup the original drawing reads its 4 A model through the normal editor'
