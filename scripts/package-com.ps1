<#
.SYNOPSIS
  Builds the installable PowerPoint COM add-in package dist\InventaSketch-AddIn and a versioned ZIP.
.DESCRIPTION
  Layout:
    AddIn\                       add-in binaries (Release, net48) incl. App\ (sidebar editor + WebAssembly engine)
    Install.cmd             per-user install without administrator rights (double-click)
    Uninstall.cmd           remove the add-in for the current user
    install.ps1, register-com.ps1, unregister-com.ps1
    LICENSE, README.txt
  The sidebar needs the built web UI (hosts\office-web\dist with sidebar.html); build it first (npm run build) or the
  package warns and the sidebar shows a hint.
.PARAMETER Version
  Version for the ZIP name (default: from Directory.Build.props).
#>
param([string]$Version = '')

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$dotnet = $null
foreach ($c in @((Get-Command dotnet -ErrorAction SilentlyContinue).Source, (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'))) {
    if ($c -and (Test-Path $c) -and ((& $c --list-sdks 2>$null) -match '^10\.')) { $dotnet = $c; break }
}
if (-not $dotnet) { throw 'No .NET 10 SDK found; run scripts\build.ps1 once (installs it user-locally).' }
if (-not $Version) { $Version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup[0].Version }

$project = Join-Path $root 'hosts\powerpoint-com\InventaSketch.AddIn\InventaSketch.AddIn.csproj'
& $dotnet build $project -c Release
if ($LASTEXITCODE -ne 0) { throw 'COM add-in build failed.' }

$out = Join-Path $root 'dist\InventaSketch-AddIn'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
$addin = Join-Path $out 'AddIn'
New-Item -ItemType Directory -Force $addin | Out-Null
$bin = Join-Path $root 'hosts\powerpoint-com\InventaSketch.AddIn\bin\Release\net48'
Get-ChildItem -LiteralPath $bin | ForEach-Object {
    if ($_.Name -ne 'App') { Copy-Item -LiteralPath $_.FullName -Destination $addin -Recurse -Force }
}
Get-ChildItem $addin -Recurse -Filter *.pdb | Remove-Item
Get-ChildItem $addin -Recurse -Filter *.xml | Where-Object { $_.Name -like 'InventaSketch.*.xml' } | Remove-Item
$web = Join-Path $root 'hosts\office-web\dist'
if (Test-Path (Join-Path $web 'sidebar.html')) {
    Copy-Item $web (Join-Path $addin 'App') -Recurse -Force
    Remove-Item (Join-Path $addin 'App\manifest.xml'), (Join-Path $addin 'App\dev.html') -ErrorAction SilentlyContinue
} else {
    Write-Warning 'hosts\office-web\dist\sidebar.html missing: the sidebar editor will show a hint. Build the web UI first.'
}
foreach ($f in 'install-com-files.ps1', 'register-com.ps1', 'unregister-com.ps1') { Copy-Item (Join-Path $PSScriptRoot $f) $out }
Copy-Item (Join-Path $root 'LICENSE') $out

$install = @'
<#
  Installs the InventaSketch PowerPoint add-in for the current user (no administrator rights):
  copies AddIn\ to %LOCALAPPDATA%\InventaSketch\AddIn and registers it (HKCU). Close PowerPoint first.
#>
$ErrorActionPreference = 'Stop'
$here = Split-Path $MyInvocation.MyCommand.Path -Parent
$target = Join-Path $env:LOCALAPPDATA 'InventaSketch\AddIn'
$de = (Get-UICulture).TwoLetterISOLanguageName -eq 'de'
function T([string]$en, [string]$deText) { if ($de) { $deText } else { $en } }
$binaries = Join-Path $here 'AddIn'
$sidebar = Join-Path $binaries 'App'
if (!(Test-Path -LiteralPath $sidebar)) { $sidebar = $null }
& (Join-Path $here 'install-com-files.ps1') -Binaries $binaries -Sidebar $sidebar
# Ribbon cache for the first start: PowerPoint then gets the ribbon without waiting for the module library (Office
# disables add-ins that start slowly). Runs in its own process so no file stays locked; failure only slows the first start.
$dll = (Join-Path $target 'InventaSketch.AddIn.dll').Replace("'", "''")
$warm = & powershell -NoProfile -ExecutionPolicy Bypass -Command "try { [void][Reflection.Assembly]::LoadFrom('$dll'); [InventaSketch.AddIn.Connect]::WarmRibbonCache() } catch { 0 }"
if ("$warm".Trim() -ne '2') { Write-Warning (T 'Ribbon cache not prepared; the first start of PowerPoint may take a little longer.' 'Menüband-Cache nicht vorbereitet; der erste Start von PowerPoint kann etwas länger dauern.') }
Write-Host ''
Write-Host (T 'InventaSketch is installed. Start PowerPoint: tab "InventaSketch".' 'InventaSketch ist installiert. PowerPoint starten: Register "InventaSketch".')
'@
Set-Content -Path (Join-Path $out 'install.ps1') -Value $install -Encoding UTF8

$uninstall = @'
$ErrorActionPreference = 'Stop'
if (Get-Process POWERPNT -ErrorAction SilentlyContinue) {
    if ((Get-UICulture).TwoLetterISOLanguageName -eq 'de') { throw 'Bitte PowerPoint vor der Deinstallation schließen.' }
    throw 'Close PowerPoint before uninstalling the add-in.'
}
& (Join-Path $PSScriptRoot 'unregister-com.ps1')
$target = Join-Path ([IO.Path]::GetFullPath($env:LOCALAPPDATA)) 'InventaSketch\AddIn'
if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
'@
Set-Content -LiteralPath (Join-Path $out 'uninstall.ps1') -Value $uninstall -Encoding UTF8
$cmdInstall = "@echo off`r`npowershell -NoProfile -ExecutionPolicy Bypass -File `"%~dp0install.ps1`"`r`nset iskResult=%errorlevel%`r`npause`r`nexit /b %iskResult%`r`n"
$cmdRemove = $cmdInstall.Replace('install.ps1', 'uninstall.ps1')
[IO.File]::WriteAllText((Join-Path $out 'Install.cmd'), $cmdInstall)
[IO.File]::WriteAllText((Join-Path $out 'Uninstall.cmd'), $cmdRemove)
$readme = "InventaSketch $Version - PowerPoint add-in (Windows)`r`n`r`nInstall: close PowerPoint, double-click Install.cmd (no administrator rights needed).`r`nUninstall: Uninstall.cmd.`r`nLog: %LOCALAPPDATA%\InventaSketch\addin.log`r`nSource and documentation: https://github.com/maxwxyz/InventaSketch`r`n`r`nDeutsch: PowerPoint schliessen, Install.cmd doppelklicken (keine Administratorrechte noetig).`r`nEntfernen: Uninstall.cmd doppelklicken.`r`n"
[IO.File]::WriteAllText((Join-Path $out 'README.txt'), $readme)

$zip = Join-Path $root "dist\InventaSketch-AddIn-$Version.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path (Join-Path $out '*') -DestinationPath $zip
Write-Host "Package: $out"
Write-Host "ZIP:     $zip"
