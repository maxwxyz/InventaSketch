<#
  Stages the add-in and its matching sidebar before replacing the current user's installation.
  Both the developer installer and the packaged installer use this script.
#>
param(
    [Parameter(Mandatory)][string]$Binaries,
    [string]$Sidebar
)
$ErrorActionPreference = 'Stop'
if (Get-Process POWERPNT -ErrorAction SilentlyContinue) {
    if ((Get-UICulture).TwoLetterISOLanguageName -eq 'de') { throw 'Bitte PowerPoint beenden und die Installation erneut starten.' }
    throw 'Close PowerPoint and run the installer again.'
}
$parent = Join-Path ([IO.Path]::GetFullPath($env:LOCALAPPDATA)) 'InventaSketch'
$target = Join-Path $parent 'AddIn'
$suffix = [Guid]::NewGuid().ToString('N')
$stage = Join-Path $parent ("AddIn-new-" + $suffix)
$previous = Join-Path $parent ("AddIn-previous-" + $suffix)
$moved = $false
$installed = $false
try {
    [void][IO.Directory]::CreateDirectory($stage)
    foreach ($file in Get-ChildItem -LiteralPath $Binaries -Force) {
        if ($file.Name -ne 'App') { Copy-Item -LiteralPath $file.FullName -Destination $stage -Recurse }
    }
    $main = Join-Path $stage 'InventaSketch.AddIn.dll'
    [void][Reflection.AssemblyName]::GetAssemblyName($main)
    foreach ($name in 'InventaSketch.Core.dll', 'InventaSketch.Engine.dll') {
        if (!(Test-Path -LiteralPath (Join-Path $stage $name) -PathType Leaf)) { throw "Incomplete add-in package: $name" }
    }
    if ($Sidebar) {
        if (!(Test-Path -LiteralPath (Join-Path $Sidebar 'sidebar.html') -PathType Leaf)) { throw "Missing sidebar.html in $Sidebar" }
        Copy-Item -LiteralPath $Sidebar -Destination (Join-Path $stage 'App') -Recurse
    }
    Get-ChildItem -LiteralPath $stage -Recurse -File | Unblock-File
    if (Test-Path -LiteralPath $target) {
        Move-Item -LiteralPath $target -Destination $previous
        $moved = $true
    }
    Move-Item -LiteralPath $stage -Destination $target
    $installed = $true
    & (Join-Path $PSScriptRoot 'register-com.ps1') -AddInPath (Join-Path $target 'InventaSketch.AddIn.dll')
}
catch {
    if ($installed) { Move-Item -LiteralPath $target -Destination $stage }
    if ($moved) { Move-Item -LiteralPath $previous -Destination $target }
    throw
}
finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
if ($moved) { Remove-Item -LiteralPath $previous -Recurse -Force }
