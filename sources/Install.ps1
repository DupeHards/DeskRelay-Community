param([Parameter(Mandatory=$true)][string]$JobPath)
$ErrorActionPreference = 'Stop'
$job = Get-Content -LiteralPath $JobPath -Raw -Encoding UTF8 | ConvertFrom-Json
$logPath = Join-Path (Split-Path -Parent $JobPath) 'installation.log'
$resultPath = Join-Path (Split-Path -Parent $JobPath) 'result.json'
function Log([string]$message) { Add-Content -LiteralPath $logPath -Value ('[{0}] {1}' -f (Get-Date -Format 'HH:mm:ss'), $message) -Encoding UTF8 }
$ok = 0; $failed = 0
try {
    Import-Module PrintManagement -ErrorAction Stop
    if ((Get-Service Spooler).Status -ne 'Running') { throw 'Le service Spouleur doit être démarré.' }
    # Prévalidation de tout le site avant de modifier Windows.
    foreach ($printer in $job.printers) {
        $ip = $null
        if (-not [Net.IPAddress]::TryParse([string]$printer.ip, [ref]$ip)) { throw "Adresse IP invalide : $($printer.ip)" }
        if ([string]::IsNullOrWhiteSpace($printer.name) -or [string]::IsNullOrWhiteSpace($printer.driver)) { throw 'Nom ou pilote manquant.' }
        if ($printer.port -lt 1 -or $printer.port -gt 65535) { throw 'Port TCP invalide.' }
        if ($printer.inf -and (-not (Test-Path -LiteralPath $printer.inf -PathType Leaf))) { throw "Fichier INF introuvable : $($printer.inf)" }
        $existing = @(Get-Printer | Where-Object Name -eq $printer.name)
        $portName = [string]$printer.ip
        if ($existing.Count -gt 0 -and ($existing[0].DriverName -ne $printer.driver -or $existing[0].PortName -ne $portName)) { throw "Une imprimante nommée '$($printer.name)' existe avec une autre configuration. Aucun remplacement automatique." }
        $existingPort = @(Get-PrinterPort | Where-Object Name -eq $portName)
        if ($existingPort.Count -gt 0 -and ($existingPort[0].PrinterHostAddress -ne $printer.ip -or $existingPort[0].PortNumber -ne $printer.port)) { throw "Le port '$portName' existe avec une autre configuration." }
        if (-not $printer.inf -and -not @(Get-PrinterDriver | Where-Object Name -eq $printer.driver).Count) { throw "Pilote absent et aucun fichier INF fourni : $($printer.driver)" }
    }
    foreach ($printer in $job.printers) {
        try {
            Log "Installation : $($printer.name) ($($printer.ip))"
            if (-not @(Get-PrinterDriver | Where-Object Name -eq $printer.driver).Count) {
                if ($printer.inf) {
                    $output = & "$env:windir\System32\pnputil.exe" /add-driver $printer.inf 2>&1
                    $code = $LASTEXITCODE
                    Log ($output -join [Environment]::NewLine)
                    if ($code -ne 0 -and $code -ne 3010) { throw "Échec d'ajout du pilote (code $code)." }
                    if ($code -eq 3010) { Log 'Windows demande un redémarrage pour ce pilote.' }
                }
                Add-PrinterDriver -Name $printer.driver
            }
            $portName = [string]$printer.ip
            if (-not @(Get-PrinterPort | Where-Object Name -eq $portName).Count) {
                Add-PrinterPort -Name $portName -PrinterHostAddress $printer.ip -PortNumber $printer.port
            }
            if (-not @(Get-Printer | Where-Object Name -eq $printer.name).Count) {
                Add-Printer -Name $printer.name -DriverName $printer.driver -PortName $portName
            }
            $installed = Get-Printer | Where-Object Name -eq $printer.name
            if (-not $installed -or $installed.DriverName -ne $printer.driver -or $installed.PortName -ne $portName) { throw 'Vérification de la configuration échouée.' }
            if ($printer.tray -or $printer.paper) {
                if (-not ('TraySettings' -as [type])) { Add-Type -Path (Join-Path (Split-Path -Parent $JobPath) 'TraySettings.cs') -ReferencedAssemblies System.Drawing,System.Core }
                [TraySettings]::Apply([string]$printer.name,[string]$printer.tray,[string]$printer.paper)
                Log "Préférences globales vérifiées : bac=$($printer.tray), format=$($printer.paper). Le type de papier reste celui du pilote."
            }
            Log "OK : $($printer.name)"
            $ok++
        } catch { Log "ERREUR : $($_.Exception.Message)"; $failed++ }
    }
} catch { Log "ERREUR : $($_.Exception.Message)"; $failed = @($job.printers).Count }
Log "Terminé : $ok réussie(s), $failed échec(s)."
@{ ok = $ok; failed = $failed } | ConvertTo-Json | Set-Content -LiteralPath $resultPath -Encoding UTF8
if ($failed -gt 0) { exit 1 }
