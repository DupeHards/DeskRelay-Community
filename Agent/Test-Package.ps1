param([string]$Msi=(Join-Path $PSScriptRoot 'bin\dist\DeskRelay-Agent-0.6.0-win-x64.msi'))
$ErrorActionPreference='Stop'
$wi=New-Object -ComObject WindowsInstaller.Installer
$db=$wi.OpenDatabase((Resolve-Path $Msi).Path,0)
function Test-TableRow([string]$Table,[hashtable]$Columns){
    $view=$db.OpenView("SELECT * FROM $Table")
    $view.Execute()
    try {
        $row=$view.Fetch()
        if(!$row){throw "Missing $Table"}
        foreach($key in $Columns.Keys){
            if($row.StringData([int]$key) -ne $Columns[$key]){throw "Invalid $Table column $key"}
        }
        if($view.Fetch()){throw "Unexpected row in $Table"}
    } finally { $view.Close() }
}
Test-TableRow ServiceInstall @{2='DeskRelayAgent';4='16';5='2';9='NT AUTHORITY\LocalService';12='Agent'}
Test-TableRow ServiceControl @{2='DeskRelayAgent';3='163';5='1'}
Test-TableRow CreateFolder @{1='DATA';2='State'}
Test-TableRow MsiLockPermissionsEx @{2='DATA';3='CreateFolder';4='D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1301bf;;;LS)'}
Test-TableRow File @{1='AgentExe';2='Agent'}
[xml]$policy=Get-Content (Join-Path $PSScriptRoot 'GPO/DeskRelay.admx') -Raw -Encoding UTF8
$p=$policy.policyDefinitions.policies.policy
if($p.class -ne 'Machine' -or $p.valueName -ne 'Enabled' -or $p.disabledValue.decimal.value -ne '0'){throw 'Machine policy'}
foreach($lang in 'fr-FR','en-US'){
    [xml]$res=Get-Content (Join-Path $PSScriptRoot "GPO/$lang/DeskRelay.adml") -Raw -Encoding UTF8
    $controls=$res.policyDefinitionResources.resources.presentationTable.presentation.ChildNodes
    if(Compare-Object @($p.elements.ChildNodes | ForEach-Object {$_.GetAttribute('id')}) @($controls | ForEach-Object {$_.GetAttribute('refId')})){throw "Resources $lang"}
    foreach($match in [regex]::Matches($policy.OuterXml,'\$\(string\.(\w+)\)')){
        if($match.Groups[1].Value -notin $res.policyDefinitionResources.resources.stringTable.string.id){throw "String $lang"}
    }
}
'OK - MSI service, startup, removal, data ACL, ADMX and both ADML files'
