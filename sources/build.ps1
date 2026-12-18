param([string]$OutputPath)
$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Compilateur .NET Framework introuvable.' }
if (-not $OutputPath) {
    $OutputPath = Join-Path (Split-Path -Parent $PSScriptRoot) 'DeskRelay.exe'
}

$references = @(
    'System.Windows.Forms.dll'
    'System.Drawing.dll'
    'System.Management.dll'
    'System.ServiceProcess.dll'
    'Microsoft.CSharp.dll'
    'System.Web.Extensions.dll'
    'System.IO.Compression.dll'
    'System.IO.Compression.FileSystem.dll'
)

$resources = @(
    'DriversCatalog.txt'
    'Install.ps1'
    'MigrationGuide.txt'
    'Shared.ps1'
    'TraySettings.cs' # Compile par Install.ps1 pour regler les bacs.
)

$sources = @(
    'Administration.cs'
    'App.cs'
    'Core\AuditContracts.cs'
    'Core\MigrationContracts.cs'
    'Core\MigrationPlan.cs'
    'AssemblyInfo.cs'
    'Appearance.cs'
    'ApplicationSettingsUi.cs'
    'Audit.cs'
    'AuditUi.cs'
    'Bundle.cs'
    'Catalog.cs'
    'DatabaseMerge.cs'
    'DatabaseUi.cs'
    'Diagnostic.cs'
    'Workspaces.cs'
    'Groups.cs'
    'HelpUi.cs'
    'Knowledge.cs'
    'KnowledgeTransfer.cs'
    'MaintenanceUi.cs'
    'MaintenanceUpdates.cs'
    'Migration.cs'
    'MigrationInventory.cs'
    'MigrationRecovery.cs'
    'MigrationUi.cs'
    'NetworkScan.cs'
    'NetworkScanExport.cs'
    'NetworkScanUi.cs'
    'NetworkTools.cs'
    'OutlookMigration.cs'
    'PrinterDiscovery.cs'
    'Search.cs'
    'Settings.cs'
    'Themes.cs'
    'UnifiedStore.cs'
    'WindowsMaintenance.cs'
)
$arguments = @(
    '/nologo'
    '/target:winexe'
    '/platform:x64'
    "/win32manifest:$PSScriptRoot\DeskRelay.manifest"
    "/out:$OutputPath"
)
$arguments += $references | ForEach-Object { "/reference:$_" }
$arguments += $resources | ForEach-Object { "/resource:$PSScriptRoot\$_,$_" }
$arguments += $sources | ForEach-Object { Join-Path $PSScriptRoot $_ }

$driverArchive = Join-Path $PSScriptRoot 'Drivers.zip'
$temporaryArchive = !(Test-Path -LiteralPath $driverArchive)
if ($temporaryArchive) {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $driverArchive = Join-Path ($PSScriptRoot) ([Guid]::NewGuid().ToString() + '.zip')
    $archive = [IO.Compression.ZipFile]::Open($driverArchive, [IO.Compression.ZipArchiveMode]::Create)
    $archive.Dispose()
}
$arguments += "/resource:$driverArchive,Drivers.zip"
$icon = Join-Path $PSScriptRoot ([Guid]::NewGuid().ToString() + '.ico')
try {
    [IO.File]::WriteAllBytes($icon,[Convert]::FromBase64String([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'DeskRelay.ico.b64'))))
    $arguments += "/win32icon:$icon"
    $arguments += "/resource:$icon,DeskRelay.ico"
    & $compiler @arguments
} finally {
    if (Test-Path -LiteralPath $icon) { Remove-Item -LiteralPath $icon }
    if ($temporaryArchive) { Remove-Item -LiteralPath $driverArchive } }
if ($LASTEXITCODE -ne 0) { throw 'Compilation échouée.' }
