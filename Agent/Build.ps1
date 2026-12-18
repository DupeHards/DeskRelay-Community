param([string]$Feed)
$ErrorActionPreference='Stop'
$env:DOTNET_ROLL_FORWARD='Major'
Push-Location $PSScriptRoot
try {
    $out=New-Item -ItemType Directory -Force -Path bin/dist
    $payload=Join-Path $out.FullName 'payload'
    $source=if($Feed){@('--source',$Feed)}else{@()}
    dotnet publish DeskRelay.Agent.csproj -c Release -o $payload @source
    if($LASTEXITCODE){throw 'Publish failed'}
    $exe=Join-Path $payload 'DeskRelay.Agent.exe'
    & $exe --self-test
    if($LASTEXITCODE){throw 'Self-test failed'}
    $msi=Join-Path $out.FullName 'DeskRelay-Agent-0.4.0-win-x64.msi'
    wix build Installer.wxs -arch x64 -d "Payload=$payload" -intermediateFolder "$PSScriptRoot\obj\wix" -o $msi
    if($LASTEXITCODE){throw 'WiX failed'}
    Get-FileHash $msi
} finally {Pop-Location}
