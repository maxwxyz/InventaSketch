# Runs the complete installation/rollback/unregistration paths against memory, without touching the Windows registry.
param([string]$AddInPath = (Join-Path $PSScriptRoot '..\..\hosts\powerpoint-com\InventaSketch.AddIn\bin\Release\net48\InventaSketch.AddIn.dll'))
$ErrorActionPreference = 'Stop'
$scripts = Join-Path $PSScriptRoot '..\..\scripts'
$store = @{ Keys = @{}; FailPath = ''; Faulted = $false }

class IskTestKey {
    [hashtable]$Store
    [string]$Name
    [string]$PSChildName
    [string]$PSPath
    [int]$ValueCount
    [int]$SubKeyCount
    IskTestKey([hashtable]$store, [string]$path) {
        $this.Store = $store
        $this.Name = $this.PSPath = $path
        $this.PSChildName = ($path -split '\\')[-1]
        $this.ValueCount = $store.Keys[$path].Count
        $prefix = $path.TrimEnd('\') + '\'
        foreach ($key in $store.Keys.Keys) {
            if ($key.StartsWith($prefix) -and !$key.Substring($prefix.Length).Contains('\') -and $key -ne $path) {
                $this.SubKeyCount++
            }
        }
    }
    [string[]]GetValueNames() { return @($this.Store.Keys[$this.Name].Keys) }
    [object]GetValue([string]$name) { return $this.GetValue($name, $null, 0) }
    [object]GetValue([string]$name, [object]$defaultValue, [int]$options) {
        if (!$this.Store.Keys[$this.Name].ContainsKey($name)) { return $defaultValue }
        return $this.Store.Keys[$this.Name][$name].Value
    }
    [object]GetValueKind([string]$name) { return $this.Store.Keys[$this.Name][$name].Kind }
    [void]SetValue([string]$name, [object]$value, [Microsoft.Win32.RegistryValueKind]$kind) {
        if (!$this.Store.Faulted -and $this.Name -eq $this.Store.FailPath -and $name -eq 'CodeBase') {
            $this.Store.Faulted = $true
            throw 'Deliberate installation failure'
        }
        $this.Store.Keys[$this.Name][$name] = @{ Value = $value; Kind = $kind }
    }
    [void]DeleteValue([string]$name, [bool]$throwOnMissing) { $this.Store.Keys[$this.Name].Remove($name) }
    [IskTestKey]OpenSubKey([string]$leaf, [bool]$writable) {
        $path = $this.Name.TrimEnd('\') + '\' + $leaf
        if (!$this.Store.Keys.ContainsKey($path)) { throw "Missing fake key $path" }
        return [IskTestKey]::new($this.Store, $path)
    }
    [void]Dispose() {}
}

# These commands intercept every registry-provider operation used by the two production scripts.
function Test-Path([Alias('LiteralPath')]$Path) { return $store.Keys.ContainsKey($Path) }
function Get-Item([Alias('LiteralPath')]$Path) {
    if (!$store.Keys.ContainsKey($Path)) { throw "Missing fake registry key $Path" }
    return [IskTestKey]::new($store, $Path)
}
function New-Item($Path, [switch]$Force) { $store.Keys[$Path] = @{} }
function Get-ChildItem([Alias('LiteralPath')]$Path) {
    $prefix = $Path.TrimEnd('\') + '\'
    foreach ($key in $store.Keys.Keys) {
        if ($key.StartsWith($prefix) -and !$key.Substring($prefix.Length).Contains('\')) { Get-Item $key }
    }
}
function Remove-Item([Alias('LiteralPath')]$Path, [switch]$Force, [switch]$Recurse) {
    foreach ($key in @($store.Keys.Keys)) {
        if ($key -eq $Path -or ($Recurse -and $key.StartsWith($Path + '\'))) { $store.Keys.Remove($key) }
    }
}
function Remove-ItemProperty([Alias('LiteralPath')]$Path, $Name, $ErrorAction) { (Get-Item $Path).DeleteValue($Name, $false) }
function Set-Fixture($Path, $Name, $Value, $Kind = [Microsoft.Win32.RegistryValueKind]::String) {
    if (!$store.Keys.ContainsKey($Path)) {
        $parent = Split-Path -Parent $Path
        if ($parent) { Set-Fixture $parent $null $null }
        $store.Keys[$Path] = @{}
    }
    if ($null -ne $Name) { (Get-Item $Path).SetValue($Name, $Value, $Kind) }
}
function Snapshot {
    foreach ($path in ($store.Keys.Keys | Sort-Object)) {
        $path
        foreach ($name in ($store.Keys[$path].Keys | Sort-Object)) {
            $v = $store.Keys[$path][$name]
            "$name|$($v.Kind)|$($v.Value -join ',')"
        }
    }
}
function Verify([bool]$ok, [string]$message) { if (!$ok) { throw $message }; Write-Host "PASS $message" }

$progId = 'InventaSketch.AddIn.Connect'
$inproc = 'HKCU:\Software\Classes\CLSID\{1D58D258-A932-4753-9EAA-309C5736FE34}\InprocServer32'
$res = 'HKCU:\Software\Microsoft\Office\16.0\PowerPoint\Resiliency'
$history = "$res\DisabledItems"
$exc = "$res\DoNotDisableAddinList"
Set-Fixture $inproc 'CodeBase' 'old location'
Set-Fixture $inproc '' 'existing default'
Set-Fixture $inproc 'Custom' 'preserve'
Set-Fixture "$inproc\0.0.0.1" 'Class' $progId
Set-Fixture "$inproc\0.0.0.1" 'Assembly' 'InventaSketch.AddIn, Version=0.0.0.1'
Set-Fixture "$inproc\1.2.3.4" 'Class' 'Unrelated.AddIn'
Set-Fixture $history 'own' ([Text.Encoding]::Unicode.GetBytes("head$([char]0)C:\Apps\InventaSketch.AddIn.dll")) Binary
Set-Fixture $history 'ownProgId' ([Text.Encoding]::Unicode.GetBytes($progId)) Binary
Set-Fixture $history 'foreign' ([Text.Encoding]::Unicode.GetBytes('C:\Projects\InventaSketch\Draft.pptx')) Binary
Set-Fixture $history 'similar' 'InventaSketch.AddIn.Connect.Helper'
Set-Fixture $exc 'Unrelated.AddIn' 1 DWord
$baseline = (Snapshot) -join [Environment]::NewLine
$store.FailPath = 'HKCU:\Software\Classes\CLSID\{3E4B8064-5C25-452F-8F79-22581212A547}\InprocServer32'
try { & (Join-Path $scripts 'register-com.ps1') -AddInPath $AddInPath -Quiet } catch { if (!$store.Faulted) { throw } }
Verify ($store.Faulted -and $baseline -ceq ((Snapshot) -join [Environment]::NewLine)) 'a failure at the second COM class restores every original key, value, type and default'

& (Join-Path $scripts 'register-com.ps1') -AddInPath $AddInPath -Quiet
Verify ((Get-Item $inproc).GetValue('CodeBase') -like 'file:*InventaSketch.AddIn.dll' -and (Get-Item $inproc).GetValue('Custom') -eq 'preserve') 'registration updates the expected assembly and preserves unrelated values'
Verify (!(Test-Path "$inproc\0.0.0.1") -and (Test-Path "$inproc\1.2.3.4")) 'only obsolete versions owned by this class are cleaned'
Verify (((Get-Item $history).GetValueNames() | Sort-Object) -join ',' -ceq 'foreign,similar') 'only exact disabled DLL or ProgID entries are cleared'
Set-Fixture "HKLM:\Software\Microsoft\Office\PowerPoint\Addins\$progId" 'LoadBehavior' 3 DWord
& (Join-Path $scripts 'unregister-com.ps1') -Scope User
Verify ((Get-Item $exc).GetValue($progId) -eq 1) 'machine registration retains the shared per-user exception'
& (Join-Path $scripts 'unregister-com.ps1') -Scope Machine
Verify (((Get-Item $exc).GetValueNames() -join '') -eq 'Unrelated.AddIn') 'removing the final installation keeps unrelated exceptions'
Verify (((Get-Item $history).GetValueNames() | Sort-Object) -join ',' -ceq 'foreign,similar') 'unregistration preserves other disabled items'
