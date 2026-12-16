param([Parameter(Mandatory=$true)][string]$JobPath)
$ErrorActionPreference='Stop'
$job=Get-Content -LiteralPath $JobPath -Raw -Encoding UTF8 | ConvertFrom-Json
$folder=Split-Path -Parent $JobPath
$ok=0; $failed=0
Import-Module PrintManagement
foreach($printer in $job.printers) {
    try {
        Add-Content -LiteralPath (Join-Path $folder 'installation.log') -Value "Connexion au partage $($printer.share) pour l'utilisateur courant..." -Encoding UTF8
        $path=[string]$printer.share
        if($path -notmatch '^\\\\[^\\]+\\[^\\]+$') { throw 'Chemin de partage invalide.' }
        # Windows gère le nom, les droits et le pilote de la connexion partagée.
        $existing=@(Get-Printer | Where-Object { $_.Name -eq $path -or ($_.ComputerName -eq ($path -split '\\')[2] -and $_.ShareName -eq ($path -split '\\')[3]) })
        if($existing.Count -eq 0) { Add-Printer -ConnectionName $path }
        $connected=@(Get-Printer | Where-Object { $_.Name -eq $path -or (([string]$_.ComputerName).TrimStart('\') -eq ($path -split '\\')[2] -and $_.ShareName -eq ($path -split '\\')[3]) })
        if($connected.Count -eq 0) { throw 'Windows ne confirme pas la connexion au partage.' }
        Add-Content -LiteralPath (Join-Path $folder 'installation.log') -Value "OK partage : $path. Nom et préférences gérés par le PC hôte." -Encoding UTF8
        $ok++
    } catch { Add-Content -LiteralPath (Join-Path $folder 'installation.log') -Value "ERREUR partage : $($_.Exception.Message). Vérifiez le partage, les droits et le pilote sur le PC hôte ; Windows peut demander une installation administrateur du pilote." -Encoding UTF8; $failed++ }
}
@{ok=$ok;failed=$failed} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $folder 'shared-result.json') -Encoding UTF8
if($failed -gt 0) { exit 1 }
