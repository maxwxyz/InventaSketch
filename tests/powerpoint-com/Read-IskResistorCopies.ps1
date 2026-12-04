# Inspect the two saved slides of the release-roundtrip fixture without opening PowerPoint.
param([Parameter(Mandatory)][string]$Path)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$file = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Path).Path)

function Read-XmlEntry([string]$name) {
    $entry = $file.GetEntry($name)
    if (-not $entry) { throw "Missing package entry $name." }
    $stream = $entry.Open()
    try {
        $xml = New-Object Xml.XmlDocument
        $xml.XmlResolver = $null
        $xml.Load($stream)
        return ,$xml
    }
    finally { $stream.Dispose() }
}

try {
    $custom = Read-XmlEntry 'docProps/custom.xml'
    $properties = @{}
    foreach ($property in $custom.DocumentElement.ChildNodes) {
        $key = $property.GetAttribute('name')
        if ($key -notlike 'ISK_*') { continue }
        if ($properties.ContainsKey($key)) { throw "Duplicate document property $key." }
        $properties[$key] = $property.InnerText
    }
    foreach ($page in 1, 2) {
        $slide = Read-XmlEntry "ppt/slides/slide$page.xml"
        $ns = New-Object Xml.XmlNamespaceManager $slide.NameTable
        $ns.AddNamespace('p', 'http://schemas.openxmlformats.org/presentationml/2006/main')
        $top = $slide.SelectNodes('/p:sld/p:cSld/p:spTree/*/*/p:cNvPr', $ns)
        $names = @($top | ForEach-Object { $_.GetAttribute('name') } | Where-Object { $_ -like 'ISK:elec.resistor:*' })
        if ($names.Count -ne 1 -or $names[0] -cnotmatch '^ISK:elec\.resistor:([A-Za-z0-9_.-]{1,64})(?:@(m[0-9a-f]{32}))?$') {
            throw "Expected one named resistor unit on slide $page."
        }
        $unit = $Matches[1]
        $mirror = if ($Matches[2]) { $Matches[2] } else { $unit }
        $base = 'ISK_MODEL_' + $mirror
        if (-not $properties.ContainsKey('ISK_BOUNDS_' + $mirror)) { throw "Missing bounds for slide $page / $mirror." }
        $parts = @()
        for ($i = 0; ; $i++) {
            if ($i -gt 0 -and $properties.ContainsKey("ISK_BOUNDS_${mirror}_$i")) { break }
            $key = if ($i) { "${base}_$i" } else { $base }
            if (-not $properties.ContainsKey($key)) { break }
            $parts += $properties[$key]
        }
        $encoded = $parts -join ''
        if (-not $encoded.StartsWith('isk1:')) { throw "Missing compact model for slide $page / $mirror." }
        $bytes = [Convert]::FromBase64String($encoded.Substring(5))
        $inputStream = [IO.MemoryStream]::new($bytes)
        $gzip = [IO.Compression.GZipStream]::new($inputStream, [IO.Compression.CompressionMode]::Decompress)
        $reader = [IO.StreamReader]::new($gzip)
        try { $document = $reader.ReadToEnd() | ConvertFrom-Json }
        finally { $reader.Dispose(); $gzip.Dispose(); $inputStream.Dispose() }
        $object = $document.objects.PSObject.Properties[$unit].Value
        if ($document.format -ne 'inventasketch-document' -or $object.id -cne $unit -or $object.type -cne 'elec.resistor') {
            throw "The model on slide $page does not contain the named resistor."
        }
        [pscustomobject]@{ Slide = $page; Unit = $unit; Mirror = $mirror; Current = $object.params.current; SegmentLengths = @($parts | ForEach-Object Length) }
    }
}
finally { $file.Dispose() }
