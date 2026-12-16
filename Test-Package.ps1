$ErrorActionPreference = 'Stop'
$bytes = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'DeskRelay.exe'))
$app = [Reflection.Assembly]::Load($bytes)
if ($app.GetName().Version.ToString() -ne '0.2.0.0') { throw 'Unexpected version' }
if ($app.GetManifestResourceNames() -match '\.(vbs|png)$') { throw 'Custom resources found' }
Add-Type -AssemblyName System.IO.Compression
$zip = [IO.Compression.ZipArchive]::new($app.GetManifestResourceStream('Drivers.zip'))
try { if ($zip.Entries.Count -ne 0) { throw 'Bundled drivers found' } } finally { $zip.Dispose() }
if ([SettingsStore]::Drivers().Count) { throw 'Driver catalog is not empty' }
$temp = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
try {
    $db = [UnifiedStore]::Load($temp.FullName)
    if (!$db -or $db.Catalog.groups.Count -or $db.Catalog.sites.Count -or $db.Knowledge.Count) { throw 'Unexpected data' }
    'OK - version, resources and empty database'
} finally {
    Get-ChildItem -LiteralPath $temp.FullName -File | Remove-Item
    [IO.Directory]::Delete($temp.FullName)
}

