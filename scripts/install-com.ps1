<#
.SYNOPSIS
  Builds the PowerPoint COM add-in (Release), copies it to %LOCALAPPDATA%\InventaSketch\AddIn and registers it for the
  current user. No administrator rights required. PowerPoint must be closed (files in use are otherwise locked).
#>
param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'hosts\powerpoint-com\InventaSketch.AddIn\InventaSketch.AddIn.csproj'
$out = Join-Path $root 'hosts\powerpoint-com\InventaSketch.AddIn\bin\Release\net48'

if (-not $SkipBuild) {
    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    $exe = if ($dotnet) { $dotnet.Source } else { Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe' }
    & $exe build $project -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
}
# Sidebar editor: the built web UI (hosts\office-web\dist incl. sidebar.html and the WebAssembly engine).
$webDist = Join-Path $root 'hosts\office-web\dist'
if (!(Test-Path (Join-Path $webDist 'sidebar.html'))) {
    Write-Warning 'hosts\office-web\dist\sidebar.html missing: build the web UI first (npm run build in hosts\office-web); the sidebar editor shows a hint until then.'
    $webDist = $null
}
& (Join-Path $PSScriptRoot 'install-com-files.ps1') -Binaries $out -Sidebar $webDist
