<#
.SYNOPSIS
  Removes the InventaSketch COM add-in registration (current user by default, -Scope Machine for all users).
#>
param([ValidateSet('User', 'Machine')][string]$Scope = 'User')

$ErrorActionPreference = 'Stop'
$hive = if ($Scope -eq 'Machine') { 'HKLM:' } else { 'HKCU:' }
$clsid = '{1D58D258-A932-4753-9EAA-309C5736FE34}'
$progId = 'InventaSketch.AddIn.Connect'
$paths = @(
    "$hive\Software\Classes\$progId",
    "$hive\Software\Classes\InventaSketch.AddIn.TaskPane",
    "$hive\Software\Classes\CLSID\{3E4B8064-5C25-452F-8F79-22581212A547}",
    "$hive\Software\Classes\WOW6432Node\CLSID\{3E4B8064-5C25-452F-8F79-22581212A547}",
    "$hive\Software\Classes\CLSID\$clsid",
    "$hive\Software\Classes\WOW6432Node\CLSID\$clsid",
    "$hive\Software\Microsoft\Office\PowerPoint\Addins\$progId",
    "$hive\Software\WOW6432Node\Microsoft\Office\PowerPoint\Addins\$progId"
)
foreach ($p in $paths) { if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force } }
# User and machine installations share this per-user Office exception. Keep it while another scope is still registered.
$remaining = @('HKCU:\Software', 'HKCU:\Software\WOW6432Node', 'HKLM:\Software', 'HKLM:\Software\WOW6432Node') |
    Where-Object { Test-Path -LiteralPath "$_\Microsoft\Office\PowerPoint\Addins\$progId" }
if (-not $remaining) {
    $key = 'HKCU:\Software\Microsoft\Office\16.0\PowerPoint\Resiliency\DoNotDisableAddinList'
    if (Test-Path -LiteralPath $key) {
        Remove-ItemProperty -LiteralPath $key -Name $progId -ErrorAction SilentlyContinue
    }
}
Write-Host "Unregistered ($Scope). Restart PowerPoint."
