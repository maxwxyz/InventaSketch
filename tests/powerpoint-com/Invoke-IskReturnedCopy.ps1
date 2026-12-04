<#
.SYNOPSIS
  Checks the resistor currents in a PPTX returned by LibreOffice, using the installed PowerPoint COM add-in.
.DESCRIPTION
  Run under Windows PowerShell 5.1 with PowerPoint closed. The fixture must contain a 2 A resistor on slide 1
  and a 4 A resistor on slide 2. Only a separate working copy is edited. This test requires an explicit fixture.
#>
param(
    [Parameter(Mandatory)][string]$Fixture,
    [string]$OutDir,
    [switch]$CardScreenshot
)

$ErrorActionPreference = 'Stop'
$source = Get-Item -LiteralPath $Fixture
if ($source.PSIsContainer -or $source.Extension -ne '.pptx') { throw 'The fixture must be a PPTX file.' }
if (-not $OutDir) {
    $OutDir = Join-Path $PSScriptRoot ('..\..\local-resources\powerpoint-tests\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-exchange-return')
}
$dir = (New-Item -ItemType Directory -Force -Path $OutDir).FullName
$workingCopy = Join-Path $dir ('powerpoint-edited-' + [guid]::NewGuid().ToString('N') + '.pptx')
[IO.File]::Copy($source.FullName, $workingCopy)
Import-Module (Join-Path $PSScriptRoot 'IskPowerPoint.psm1') -Force

function Enable-ReturnExplore($session, $deck) {
    $deck.Windows.Item(1).Activate()
    if ($session.App.ActivePresentation.FullName -ne $workingCopy) {
        throw "Expected the working copy to be active, got $($session.App.ActivePresentation.FullName)."
    }
    $old = [string]$session.AddIn.ValueLevel()
    if (-not $old -or -not $session.AddIn.SetValueLevel('explore') -or $session.AddIn.ValueLevel() -ne 'explore') {
        throw "Could not enable Explore in $($deck.Name), previously '$old'."
    }
    Write-IskInfo "active presentation=$($deck.Name), previous value level=$old, current value level=explore"
    return $old
}

function Test-StoredCurrents($session, [string]$file, [int]$secondAmps, [string]$phase) {
    $stored = @(& (Join-Path $PSScriptRoot 'Read-IskResistorCopies.ps1') -Path $file)
    Assert-Isk $session ($stored.Count -eq 2 -and $stored[0].Mirror -ne $stored[1].Mirror) "$phase file contains two distinct resistor mirrors"
    foreach ($item in $stored) {
        $expected = if ($item.Slide -eq 1) { '2 A' } else { "$secondAmps A" }
        Write-IskInfo "$phase OOXML slide $($item.Slide) mirror=$($item.Mirror) current=[$($item.Current)]"
        Assert-Isk $session ($item.Current -eq $expected) "$phase saved model on slide $($item.Slide) contains $expected"
    }
}

function Test-CurrentRow($session, $deck, [int]$page, [int]$amps, [string]$phase) {
    $session.Window.View.GotoSlide($page)
    $resistors = @($deck.Slides.Item($page).Shapes | Where-Object { $_.Name -like 'ISK:elec.resistor:*' })
    if ($resistors.Count -ne 1) { throw "Slide $page has $($resistors.Count) named resistor units, expected one." }
    $resistors[0].Select()
    $selected = Get-IskSelected $session
    if ($selected.Name -ne $resistors[0].Name -or $session.Window.View.Slide.SlideIndex -ne $page) {
        throw "PowerPoint did not select the resistor on slide $page."
    }
    # Query immediately after PowerPoint selects the shape. A populated row from the previous slide must fail.
    $deadline = (Get-Date).AddSeconds(10)
    do {
        $rows = ([string]$session.AddIn.Values($selected.Name)) -split '\r?\n'
        $row = @($rows | Where-Object { $_ -like 'I|*' })
        if ($row.Count) { break }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    $columns = if ($row.Count -eq 1) { $row[0] -split '\|' }
    Write-IskInfo "$phase slide $page selected=$($selected.Name) level=$($session.AddIn.ValueLevel()) current=[$row]"
    Assert-Isk $session ($columns.Count -ge 3 -and $columns[1] -eq 'entered' -and $columns[2] -eq "$amps A") "$phase COM current on slide $page is entered as $amps A"
    return $selected.Name
}

$session = $null
$previousLevel = $null
$foreign = $false
$problem = $null
try {
    $session = Start-IskSession -Scenario 'exchange-return' -OutDir $dir
    Test-StoredCurrents $session $workingCopy 4 'returned'
    $deck = $session.App.Presentations.Open($workingCopy, 0, 0, -1)
    $previousLevel = Enable-ReturnExplore $session $deck
    Test-CurrentRow $session $deck 1 2 'returned' | Out-Null
    $second = Test-CurrentRow $session $deck 2 4 'returned'
    if ($session.Failures.Count -eq 0) {
        $errorText = $session.AddIn.SetValue($second, 'I', '5 A')
        if ($errorText) { throw "The second resistor rejected the edit: $errorText" }
        if (-not $session.AddIn.SetValueLevel($previousLevel)) { throw "Could not restore $previousLevel before saving." }
        $deck.Save()
        $deck.Close()
        $previousLevel = $null
        Test-StoredCurrents $session $workingCopy 5 'reopened'
        $deck = $session.App.Presentations.Open($workingCopy, 0, 0, -1)
        $previousLevel = Enable-ReturnExplore $session $deck
        Test-CurrentRow $session $deck 1 2 'reopened' | Out-Null
        Test-CurrentRow $session $deck 2 5 'reopened' | Out-Null
        if ($CardScreenshot -and $session.Failures.Count -eq 0) {
            try {
                if ($session.AddIn.Command('val:I')) {
                    $deadline = (Get-Date).AddSeconds(5)
                    while (-not $session.AddIn.ValueCard($false) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
                    if ($session.AddIn.ValueCard($false)) { Save-IskShot $session 'reopened-slide-2-card' }
                }
            } catch { Write-IskInfo "Optional card screenshot unavailable: $_" }
            finally { try { $session.AddIn.ValueCard($true) | Out-Null } catch { Write-IskInfo "Could not close the optional card: $_" } }
        }
    }
}
catch {
    $problem = $_.Exception.Message
    $foreign = [bool]$_.Exception.Data['IskForeign']
    Write-Host ($_.InvocationInfo.PositionMessage) -ForegroundColor DarkGray
}
finally {
    try {
        if ($session -and $previousLevel -and $session.App.ActivePresentation.FullName -eq $workingCopy) {
            $session.AddIn.SetValueLevel($previousLevel) | Out-Null
        }
    }
    finally {
        if (-not $foreign) { Stop-IskSession $session -StartedHere | Out-Null }
    }
}
$failures = @(if ($session) { $session.Failures })
if ($problem) { $failures += $problem }
$result = [pscustomobject]@{
    Passed = $(if ($session) { $session.Passes } else { 0 })
    Failures = $failures
    Fixture = $source.FullName
    WorkingCopy = $workingCopy
}
$report = Join-Path $dir 'result.json'
$result | ConvertTo-Json | Set-Content -LiteralPath $report -Encoding UTF8
Write-Host "$($result.Passed) passed, $($failures.Count) failed. Report: $report"
foreach ($failure in $failures) { Write-Host $failure -ForegroundColor Red }
if ($failures.Count) { exit 1 }
exit 0
