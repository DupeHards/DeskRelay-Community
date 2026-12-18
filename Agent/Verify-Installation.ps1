# Run as administrator on an installed pilot PC. Read-only.
$ErrorActionPreference='Stop'
$service=Get-CimInstance Win32_Service -Filter "Name='DeskRelayAgent'"
if(!$service -or $service.StartMode -ne 'Auto' -or $service.State -ne 'Running' -or $service.StartName -notmatch 'LocalService$'){throw 'Service configuration or state'}
$exe=Join-Path $env:ProgramFiles 'DeskRelay Agent\DeskRelay.Agent.exe'
& $exe --check
if($LASTEXITCODE){throw 'Policy or certificate'}
$dir=Join-Path $env:ProgramData 'DeskRelayAgent'
$acl=Get-Acl -LiteralPath $dir
if(!$acl.AreAccessRulesProtected){throw 'Unexpected inherited access'}
$allowed=@('S-1-5-18','S-1-5-19','S-1-5-32-544')
foreach($rule in $acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])){
    if($rule.AccessControlType -eq 'Allow' -and $rule.IdentityReference.Value -notin $allowed){throw 'Unexpected data directory permissions'}
}
$status=Get-Content (Join-Path $dir 'status.json') -Raw | ConvertFrom-Json
$status
if($status.State -notin 'Disabled','LocalOnly','Ready','Acknowledged'){throw 'Review delivery status'}
if([datetime]::UtcNow -gt ([datetime]$status.CheckedUtc).ToUniversalTime().AddMinutes(5)){throw 'Stale status'}
'OK - automatic service, limited account, policy, permissions and fresh status'
