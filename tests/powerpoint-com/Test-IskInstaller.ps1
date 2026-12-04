# Exercises staged file replacement without starting PowerPoint or touching the registry.
param([string]$PackageDirectory)
$ErrorActionPreference = 'Stop'
if ($PackageDirectory) { $PackageDirectory = (Resolve-Path -LiteralPath $PackageDirectory).Path }
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$bin = Join-Path $repo 'hosts\powerpoint-com\InventaSketch.AddIn\bin\Release\net48'
$tmp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$work = Join-Path $tmp ('isk-installer-' + [Guid]::NewGuid().ToString('N'))
$originalLocal = $env:LOCALAPPDATA
function Assert-True([bool]$condition, [string]$message) { if (!$condition) { throw $message }; Write-Output "PASS $message" }
function Get-Process { if ($script:officeRunning) { 'POWERPNT' } }
function Expect-Failure([scriptblock]$action, [string]$message) {
    $failed = $false
    try { & $action } catch { $failed = $true }
    Assert-True $failed $message
}
try {
    $env:LOCALAPPDATA = Join-Path $work 'profile'
    $target = Join-Path $env:LOCALAPPDATA 'InventaSketch\AddIn'
    $source = Join-Path $work 'binaries'
    $sidebar = Join-Path $work 'web'
    $helper = Join-Path $work 'install-com-files.ps1'
    $registration = Join-Path $work 'register-com.ps1'
    foreach ($dir in $target, $source, $sidebar) { [void][IO.Directory]::CreateDirectory($dir) }
    $helperSource = if ($PackageDirectory) { $PackageDirectory } else { Join-Path $repo 'scripts' }
    Copy-Item -LiteralPath (Join-Path $helperSource 'install-com-files.ps1') -Destination $helper
    $marker = Join-Path $target 'previous'
    Set-Content -LiteralPath $marker -Value 'existing installation'
    $script:officeRunning = $true
    Expect-Failure { & $helper -Binaries $source -Sidebar $sidebar } 'running Office prevents replacement'
    $script:officeRunning = $false
    foreach ($assembly in 'InventaSketch.AddIn.dll', 'InventaSketch.Core.dll') {
        Copy-Item -LiteralPath (Join-Path $bin $assembly) -Destination $source
    }
    Expect-Failure { & $helper -Binaries $source -Sidebar $sidebar } 'an incomplete package is rejected'
    Assert-True (Test-Path -LiteralPath $marker) 'failed staging preserves the installed files'
    Copy-Item -LiteralPath (Join-Path $bin 'InventaSketch.Engine.dll') -Destination $source
    Expect-Failure { & $helper -Binaries $source -Sidebar $sidebar } 'an incomplete sidebar is rejected'
    Set-Content -LiteralPath (Join-Path $sidebar 'sidebar.html') -Value 'current sidebar'
    [void][IO.Directory]::CreateDirectory((Join-Path $source 'App'))
    Set-Content -LiteralPath (Join-Path $source 'App\obsolete') -Value 'old sidebar'
    Set-Content -LiteralPath $registration -Value 'param([string]$AddInPath); throw "simulated registration failure"'
    Expect-Failure { & $helper -Binaries $source -Sidebar $sidebar } 'a registration failure propagates'
    Assert-True ((Get-Content -LiteralPath $marker) -eq 'existing installation') 'failed registration restores the previous installation'
    Set-Content -LiteralPath $registration -Value 'param([string]$AddInPath); if (!(Test-Path -LiteralPath $AddInPath)) { throw "Missing target" }'
    & $helper -Binaries $source -Sidebar $sidebar
    Assert-True ((Get-Content -LiteralPath (Join-Path $target 'App\sidebar.html')) -eq 'current sidebar') 'the selected sidebar is installed'
    Assert-True (!(Test-Path -LiteralPath (Join-Path $target 'App\obsolete'))) 'stale binary-directory assets are excluded'
    Assert-True (@(Get-ChildItem -LiteralPath (Split-Path $target -Parent)).Count -eq 1) 'the installer removed its temporary staging directories'
    if ($PackageDirectory) {
        $packagedBin = Join-Path $PackageDirectory 'AddIn'
        $assembly = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $packagedBin 'InventaSketch.AddIn.dll'))
        Assert-True ($assembly.Name -eq 'InventaSketch.AddIn') 'the package contains the COM entry assembly'
        $app = Join-Path $packagedBin 'App'
        if (Test-Path -LiteralPath $app) {
            $html = Get-Content -Raw -LiteralPath (Join-Path $app 'sidebar.html')
            $assets = [regex]::Matches($html, '(?:src|href)="(?:\./|/)?(assets/[^"]+)"')
            Assert-True ($assets.Count -gt 0) 'the packaged sidebar references its built assets'
            foreach ($asset in $assets) {
                Assert-True (Test-Path -LiteralPath (Join-Path $app $asset.Groups[1].Value) -PathType Leaf) ("the package contains " + $asset.Groups[1].Value)
            }
            Assert-True (!(Test-Path -LiteralPath (Join-Path $app 'dist'))) 'the package contains a single sidebar build'
        }
        $uninstall = Join-Path $work 'uninstall.ps1'
        Copy-Item -LiteralPath (Join-Path $PackageDirectory 'uninstall.ps1') -Destination $uninstall
        $unregister = Join-Path $work 'unregister-com.ps1'
        Set-Content -LiteralPath $unregister -Value 'throw "simulated unregister failure"'
        Expect-Failure { & $uninstall } 'unregistration failure stops uninstallation'
        Assert-True (Test-Path -LiteralPath $target) 'unregistration failure leaves the install directory in place'
        Set-Content -LiteralPath $unregister -Value '# success'
        & $uninstall
        Assert-True (!(Test-Path -LiteralPath $target)) 'successful uninstallation removes the sandbox install directory'
    }
}
finally {
    $env:LOCALAPPDATA = $originalLocal
    $resolved = [IO.Path]::GetFullPath($work)
    if ((Split-Path $resolved -Parent).TrimEnd('\') -eq $tmp.TrimEnd('\') -and (Split-Path $resolved -Leaf) -match '^isk-installer-[0-9a-f]{32}$' -and (Test-Path -LiteralPath $resolved)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
