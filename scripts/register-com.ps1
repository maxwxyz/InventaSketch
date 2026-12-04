<#
.SYNOPSIS
  Registers the InventaSketch COM add-in in PowerPoint for the current user (default, no administrator rights) or,
  with -Scope Machine, for all users.
.DESCRIPTION
  Writes the COM registration under HKCU\Software\Classes (or HKLM) for 64-bit and 32-bit Office and the add-in entry
  under ...\Software\Microsoft\Office\PowerPoint\Addins. Removes Office's automatic disabling for this add-in.
  (Ported from Slidemax with the copyright holder's approval.)
.PARAMETER AddInPath
  Full path to InventaSketch.AddIn.dll.
.PARAMETER Scope
  User (HKCU, default) or Machine (HKLM, requires administrator rights).
.EXAMPLE
  .\register-com.ps1 -AddInPath "$env:LOCALAPPDATA\InventaSketch\AddIn\InventaSketch.AddIn.dll"
#>
param(
    [Parameter(Mandatory = $true)][string]$AddInPath,
    [ValidateSet('User', 'Machine')][string]$Scope = 'User',
    [switch]$Quiet
)

$ErrorActionPreference = 'Stop'
function Say([string]$text) { if (-not $Quiet) { Write-Host $text } }

if (-not [Environment]::Is64BitProcess) {
    Write-Warning 'Running in 32-bit PowerShell. Use 64-bit PowerShell so the keys land in the right registry view.'
}

$AddInPath = (Resolve-Path -LiteralPath $AddInPath).Path
$assembly = [Reflection.AssemblyName]::GetAssemblyName($AddInPath)
if ($assembly.Name -ne 'InventaSketch.AddIn') { throw "Expected the InventaSketch.AddIn assembly, found '$($assembly.Name)'." }
$hive = if ($Scope -eq 'Machine') { 'HKLM:' } else { 'HKCU:' }
$classes = "$hive\Software\Classes"
$officeRoots = if ($Scope -eq 'Machine') { @("$hive\Software\Microsoft\Office", "$hive\Software\WOW6432Node\Microsoft\Office") } else { @("$hive\Software\Microsoft\Office") }

# Record only values we change and keys we create. A failed update must leave the prior registration usable.
$changes = New-Object 'System.Collections.Generic.List[object]'
$versionRoots = New-Object 'System.Collections.Generic.List[object]'

function Open-WritableKey([string]$path) {
    $parent = Get-Item -LiteralPath (Split-Path -Parent $path)
    try { $parent.OpenSubKey((Split-Path -Leaf $path), $true) }
    finally { $parent.Dispose() }
}

function Set-Key([string]$path, [hashtable]$values) {
    if (-not (Test-Path -LiteralPath $path)) {
        $parent = Split-Path -Parent $path
        if (-not (Test-Path -LiteralPath $parent)) { Set-Key $parent @{} }
        New-Item -Path $path -Force | Out-Null
        $changes.Add(@{ Path = $path; NewKey = $true })
    }
    if ($values.Count -eq 0) { return }
    $key = Open-WritableKey $path
    try {
        foreach ($name in $values.Keys) {
            $value = $values[$name]
            $kind = if ($value -is [int]) { [Microsoft.Win32.RegistryValueKind]::DWord } else { [Microsoft.Win32.RegistryValueKind]::String }
            $old = @{ Path = $path; Name = $name; Exists = ($key.GetValueNames() -contains $name) }
            if ($old.Exists) {
                $old.Value = $key.GetValue($name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
                $old.Kind = $key.GetValueKind($name)
                if ($kind -eq $old.Kind -and [object]::Equals($old.Value, $value)) { continue }
            }
            $changes.Add($old)
            $key.SetValue($name, $value, $kind)
        }
    } finally { $key.Dispose() }
}

function Undo-KeyChanges {
    for ($i = $changes.Count - 1; $i -ge 0; $i--) {
        $entry = $changes[$i]
        try {
            if ($entry.ContainsKey('NewKey')) {
                $key = Get-Item -LiteralPath $entry.Path
                try { $empty = ($key.ValueCount -eq 0 -and $key.SubKeyCount -eq 0) } finally { $key.Dispose() }
                if ($empty) { Remove-Item -LiteralPath $entry.Path -Force }
            } else {
                $key = Open-WritableKey $entry.Path
                try {
                    if ($entry.Exists) { $key.SetValue($entry.Name, $entry.Value, $entry.Kind) }
                    else { $key.DeleteValue($entry.Name, $false) }
                } finally { $key.Dispose() }
            }
        } catch { Write-Warning "Could not restore $($entry.Path): $_" }
    }
}

function Test-OwnDisabledItem($data) {
    $text = if ($data -is [byte[]]) { [Text.Encoding]::Unicode.GetString($data) } else { [string]$data }
    foreach ($field in $text.Split([char]0)) {
        $value = $field.Trim().Trim('"')
        if ($value -ieq 'InventaSketch.AddIn.Connect' -or $value -ieq 'InventaSketch.AddIn.dll' -or
            $value.EndsWith('\InventaSketch.AddIn.dll', [StringComparison]::OrdinalIgnoreCase) -or
            $value.EndsWith('/InventaSketch.AddIn.dll', [StringComparison]::OrdinalIgnoreCase)) { return $true }
    }
    return $false
}

function Register-ComClass([string]$path, [string]$clsid, [string]$progId, [string]$className) {
    $asm = $assembly
    # CodeBase like regasm /codebase: "file:///" + path with forward slashes, NOT percent-encoded (spaces, umlauts, '#').
    $codeBase = if ($path.StartsWith('\\')) { 'file:' + $path.Replace('\', '/') } else { 'file:///' + $path.Replace('\', '/') }
    Set-Key "$classes\$progId" @{ '' = $className }
    Set-Key "$classes\$progId\CLSID" @{ '' = $clsid }
    foreach ($clsidRoot in @("$classes\CLSID", "$classes\WOW6432Node\CLSID")) {
        Set-Key "$clsidRoot\$clsid" @{ '' = $className }
        Set-Key "$clsidRoot\$clsid\ProgId" @{ '' = $progId }
        Set-Key "$clsidRoot\$clsid\Implemented Categories\{62C8FE65-4EBB-45e7-B440-6E39B2CDBF29}" @{}
        $inproc = @{ '' = 'mscoree.dll'; 'ThreadingModel' = 'Both'; 'Class' = $className; 'Assembly' = $asm.FullName; 'RuntimeVersion' = 'v4.0.30319'; 'CodeBase' = $codeBase }
        Set-Key "$clsidRoot\$clsid\InprocServer32\$($asm.Version)" @{ 'Class' = $className; 'Assembly' = $asm.FullName; 'RuntimeVersion' = 'v4.0.30319'; 'CodeBase' = $codeBase }
        Set-Key "$clsidRoot\$clsid\InprocServer32" $inproc
        $versionRoots.Add(@{ Path = "$clsidRoot\$clsid\InprocServer32"; Class = $className })
    }
}

$clsid = '{1D58D258-A932-4753-9EAA-309C5736FE34}'
$progId = 'InventaSketch.AddIn.Connect'
$res = 'HKCU:\Software\Microsoft\Office\16.0\PowerPoint\Resiliency'
try {
    Register-ComClass $AddInPath $clsid $progId 'InventaSketch.AddIn.Connect'
    Register-ComClass $AddInPath '{3E4B8064-5C25-452F-8F79-22581212A547}' 'InventaSketch.AddIn.TaskPane' 'InventaSketch.AddIn.Sidebar.TaskPaneControl'
    foreach ($office in $officeRoots) {
        Set-Key "$office\PowerPoint\Addins\$progId" @{
            'FriendlyName' = 'InventaSketch'
            'Description'  = 'Quick technical sketches and line drawings'
            'LoadBehavior' = 3
        }
    }
    Set-Key "$res\DoNotDisableAddinList" @{ $progId = 1 }
} catch {
    Undo-KeyChanges
    throw
}

# Optional cleanup runs after committing the registration. Keep the successful install if Office locks its history.
try {
    # Both COM classes, both views and the Office entry are now installed. Remove only old versions of our class.
    foreach ($root in $versionRoots) {
        foreach ($version in (Get-ChildItem -LiteralPath $root.Path)) {
            try {
                if ($version.PSChildName -match '^\d+\.\d+\.\d+\.\d+$' -and $version.PSChildName -ne $assembly.Version.ToString() -and
                    $version.GetValue('Class') -eq $root.Class -and
                    ($version.GetValue('Assembly') -split ',')[0] -eq $assembly.Name -and $version.SubKeyCount -eq 0) {
                    Remove-Item -LiteralPath $version.PSPath -Force
                }
            } catch { Write-Warning "Could not remove old COM version $($version.Name): $_" }
            finally { $version.Dispose() }
        }
    }
    if (Test-Path -LiteralPath "$res\DisabledItems") {
        $item = Open-WritableKey "$res\DisabledItems"
        try {
            foreach ($name in $item.GetValueNames()) {
                if (Test-OwnDisabledItem ($item.GetValue($name))) {
                    $item.DeleteValue($name, $false)
                    Say 'Cleared Office auto-disable entry.'
                }
            }
        } finally { $item.Dispose() }
    }
    if (Test-Path "$res\CrashingAddinList") { Remove-ItemProperty -Path "$res\CrashingAddinList" -Name $progId -ErrorAction SilentlyContinue }
} catch { Write-Warning "The add-in is registered, but Office cleanup was incomplete: $_" }

Say "Registered ($Scope): $AddInPath"
Say "Restart PowerPoint. Log: $env:LOCALAPPDATA\InventaSketch\addin.log"
