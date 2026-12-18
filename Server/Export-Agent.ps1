# Run locally as an administrator on the agent PC. Never exports a private key.
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{40}$')][string]$Thumbprint,
      [Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference='Stop'
$id=[guid]::Parse((Get-Content -LiteralPath (Join-Path $env:ProgramData 'DeskRelayAgent\device.id') -Raw).Trim())
$cert=Get-Item -LiteralPath "Cert:\LocalMachine\My\$Thumbprint"
if(!$cert.HasPrivateKey -or $cert.NotAfter -le (Get-Date) -or $cert.NotBefore -gt (Get-Date)){throw 'Invalid machine certificate'}
$public=$cert.Export([Security.Cryptography.X509Certificates.X509ContentType]::Cert)
$dest=Join-Path (Resolve-Path -LiteralPath $Directory).Path "$id.cer"
$stream=[IO.File]::Open($dest,'CreateNew','Write','None')
try{$stream.Write($public,0,$public.Length)}finally{$stream.Dispose()}
[PSCustomObject]@{DeviceId=$id;PublicCertificate=$dest;Sha256=(Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash}
