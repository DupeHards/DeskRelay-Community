[CmdletBinding()]
param([Parameter(Mandatory)][string]$Database,
      [Parameter(Mandatory)][string]$Certificate,
      [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedSha256)
$ErrorActionPreference='Stop'
$file=Get-Item -LiteralPath $Certificate
if($file.Extension -ne '.cer'){throw 'Expected a DER .cer file'}
$id=[guid]::ParseExact($file.BaseName,'D')
$stream=[IO.File]::Open($file.FullName,'Open','Read','Read')
try{
    if((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -ne $ExpectedSha256){throw 'Certificate mismatch'}
    & (Join-Path $PSScriptRoot 'DeskRelay.Server.exe') register $Database $id.ToString() $file.FullName
    if($LASTEXITCODE){throw 'Enrollment failed'}
}finally{$stream.Dispose()}
