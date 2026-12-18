param([string]$Feed,[switch]$StorageOnly)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $source=if($Feed){@('--source',$Feed)}else{@()}
    dotnet publish DeskRelay.Server.csproj -c Release -o bin/dist @source
    if($LASTEXITCODE){throw 'Publish failed'}
    & ./bin/dist/DeskRelay.Server.exe --test-storage
    if($LASTEXITCODE){throw "Storage tests failed"}
    if(!$StorageOnly){ & ./bin/dist/DeskRelay.Server.exe --self-test }
    if($LASTEXITCODE){throw 'Server test failed'}
    Get-FileHash ./bin/dist/DeskRelay.Server.exe
} finally {Pop-Location}
