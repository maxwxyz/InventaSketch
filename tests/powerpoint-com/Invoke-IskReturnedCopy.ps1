<#
.SYNOPSIS
  Checks the resistor currents in a PPTX returned by LibreOffice, using the installed PowerPoint COM add-in.
.DESCRIPTION
  Run under Windows PowerShell 5.1 with PowerPoint closed. The fixture must contain a 2 A resistor on slide 1
  and a 4 A resistor on slide 2. Only a separate working copy is edited. This test requires an explicit fixture.
#>
param(
    [Parameter(Mandatory)][string]$Fixture,
    [string]$OutDir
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
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

function Test-CurrentCard($session, $deck, [int]$page, [int]$amps, [string]$phase) {
    $session.Window.View.GotoSlide($page)
    $resistors = @($deck.Slides.Item($page).Shapes | Where-Object { $_.Name -like 'ISK:elec.resistor:*' })
    if ($resistors.Count -ne 1) { throw "Slide $page has $($resistors.Count) named resistor units, expected one." }
    $resistors[0].Select()
    $selected = Get-IskSelected $session
    if ($selected.Name -ne $resistors[0].Name -or $session.Window.View.Slide.SlideIndex -ne $page) {
        throw "PowerPoint did not select the resistor on slide $page."
    }
    $ids = Wait-IskBarIds $session { param($buttons) $buttons -contains 'values' }
    if ($ids -notcontains 'values' -or -not $session.AddIn.Command('val:I')) {
        throw "The selected resistor on slide $page did not offer its value card."
    }
    try {
        # The production pie command focuses the current textbox. Its unit can appear in a separate label.
        $deadline = (Get-Date).AddSeconds(10)
        $pattern = $null
        do {
            Start-Sleep -Milliseconds 250
            $field = [System.Windows.Automation.AutomationElement]::FocusedElement
            if ($field -and $field.Current.ProcessId -eq $pptProcessId -and
                $field.Current.ControlType -eq [System.Windows.Automation.ControlType]::Edit -and
                $session.AddIn.ValueCard($false)) {
                $null = $field.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$pattern)
            }
        } until ($pattern -or (Get-Date) -ge $deadline)
        if (-not $pattern) { throw "The current textbox did not receive focus on slide $page." }
        $display = $pattern.Current.Value.Trim()
        $rows = ([string]$session.AddIn.Values($selected.Name)) -split '\r?\n'
        $row = @($rows | Where-Object { $_ -like 'I|*' })
        $columns = if ($row.Count -eq 1) { $row[0] -split '\|' }
        Write-IskInfo "$phase slide $page current textbox=[$display] row=[$row]"
        Assert-Isk $session ($display -in @("$amps", "$amps A")) "$phase slide $page shows $amps in the current textbox"
        Assert-Isk $session ($columns.Count -ge 3 -and $columns[1] -eq 'entered' -and $columns[2] -eq "$amps A") "$phase slide $page has an entered current of $amps A"
        Save-IskShot $session "$phase-slide-$page"
    }
    finally { $session.AddIn.ValueCard($true) | Out-Null }
    return $selected.Name
}

$session = $null
$previousLevel = $null
$foreign = $false
$problem = $null
try {
    $session = Start-IskSession -Scenario 'exchange-return' -OutDir $dir
    $pptProcessId = (Get-Process POWERPNT).Id
    $previousLevel = $session.AddIn.ValueLevel()
    if (-not $session.AddIn.SetValueLevel('explore')) { throw 'Could not enable the Explore value card.' }
    $deck = $session.App.Presentations.Open($workingCopy, 0, 0, -1)
    Test-CurrentCard $session $deck 1 2 'returned' | Out-Null
    $second = Test-CurrentCard $session $deck 2 4 'returned'
    if ($session.Failures.Count -eq 0) {
        $errorText = $session.AddIn.SetValue($second, 'I', '5 A')
        if ($errorText) { throw "The second resistor rejected the edit: $errorText" }
        $deck.Save()
        $deck.Close()
        $deck = $session.App.Presentations.Open($workingCopy, 0, 0, -1)
        Test-CurrentCard $session $deck 1 2 'reopened' | Out-Null
        Test-CurrentCard $session $deck 2 5 'reopened' | Out-Null
    }
}
catch {
    $problem = $_.Exception.Message
    $foreign = [bool]$_.Exception.Data['IskForeign']
    Write-Host ($_.InvocationInfo.PositionMessage) -ForegroundColor DarkGray
}
finally {
    try {
        if ($session -and $previousLevel) { $session.AddIn.SetValueLevel($previousLevel) | Out-Null }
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
