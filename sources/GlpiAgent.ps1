$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$ProgressPreference = 'SilentlyContinue'
$WarningPreference = 'SilentlyContinue'
$session = $null
$stage = $null
$phase = 'Vérification'
$probe = {
    $ErrorActionPreference = 'Stop'
    $services = @(Get-Service -ErrorAction Stop)
    $service = @($services | Where-Object { $_.Name -eq 'glpi-agent' -or $_.DisplayName -eq 'GLPI Agent' } | Select-Object -First 1)
    $products = @(); $legacyMsi = @()
    foreach ($view in @('Registry64','Registry32')) {
        if ($view -eq 'Registry64' -and -not [Environment]::Is64BitOperatingSystem) { continue }
        $base = [Microsoft.Win32.RegistryKey]::OpenBaseKey('LocalMachine',$view)
        try {
            $root = $base.OpenSubKey('SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall')
            if ($null -ne $root) {
                try {
                    foreach ($name in $root.GetSubKeyNames()) {
                        $entry = $root.OpenSubKey($name)
                        if ($null -eq $entry) { continue }
                        try {
                            if ([string]$entry.GetValue('DisplayName') -match '^GLPI[ -]Agent(?:\s|$)') { $products += [string]$entry.GetValue('DisplayVersion') } elseif ([string]$entry.GetValue('DisplayName') -match '^FusionInventory[ -]Agent(?:\s|$)') { $legacyMsi += [string]$entry.GetValue('DisplayVersion') }
                        } finally { $entry.Dispose() }
                    }
                } finally { $root.Dispose() }
            }
        } finally { $base.Dispose() }
    }
    $legacy = $legacyMsi.Count -gt 0 -or @($services | Where-Object { $_.Name -eq 'FusionInventory-Agent' -or $_.DisplayName -eq 'FusionInventory Agent' }).Count -gt 0
    $state = if ($service.Count -gt 0) {
        switch ([string]$service[0].Status) {
            'Running' { 'Service en cours' }
            'Stopped' { 'Service arrêté' }
            default { 'Service : ' + $service[0].Status }
        }
    } elseif ($products.Count -gt 0) { 'Installé sans service détecté' }
    elseif ($legacy) { 'FusionInventory présent' } else { 'Absent (service et MSI)' }
    [pscustomobject]@{ Present = ($service.Count -gt 0 -or $products.Count -gt 0); State = $state; Version = (($products | Where-Object { $_ } | Sort-Object -Unique) -join ', ') }
}
$makeStage = {
    $ErrorActionPreference = 'Stop'
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not ([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Le compte ne dispose pas des droits administrateur sur cette cible.'
    }
    $folder = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) ('DeskRelay-GLPI-' + [Guid]::NewGuid().ToString('N'))
    (New-Item -Path $folder -ItemType Directory -ErrorAction Stop).FullName
}
$install = {
    param([string]$Folder,[string]$Template)
    $ErrorActionPreference = 'Stop'
    $file=Join-Path $Folder 'GlpiTemplate.vbs'
    $data=[Convert]::FromBase64String($Template)
    if ($data.Length -eq 0 -or $data.Length -gt 262144) { throw 'Taille du modèle VBS invalide.' }
    $stream=[IO.File]::Open($file,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try { $stream.Write($data,0,$data.Length) } finally { $stream.Dispose() }
    $process=Start-Process -FilePath (Join-Path ([Environment]::SystemDirectory) 'cscript.exe') -ArgumentList ('//B //Nologo "'+$file+'"') -WorkingDirectory $Folder -WindowStyle Hidden -Wait -PassThru
    try { $process.ExitCode } finally { $process.Dispose() }
}
$cleanup = {
    param([string]$Folder)
    $expectedParent = [Environment]::GetFolderPath('ProgramFiles')
    if ([IO.Path]::GetDirectoryName($Folder) -ne $expectedParent -or [IO.Path]::GetFileName($Folder) -notmatch '^DeskRelay-GLPI-[a-f0-9]{32}$') { return }
    if (Test-Path -LiteralPath $Folder) {
        $item=Get-Item -LiteralPath $Folder
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { return }
        $file=Join-Path $Folder 'GlpiTemplate.vbs'
        if (Test-Path -LiteralPath $file -PathType Leaf) { [IO.File]::Delete($file) }
        [IO.Directory]::Delete($Folder,$false)
    }
}
function Invoke-Target {
    param([scriptblock]$Command,[object[]]$Values)
    if ($null -ne $session) { Invoke-Command -Session $session -ScriptBlock $Command -ArgumentList $Values }
    else { & $Command @Values }
}
try {
    $request = [Console]::In.ReadToEnd() | ConvertFrom-Json
        $target = [string]$request.Target
        if ($target -notmatch '^[A-Za-z0-9][A-Za-z0-9.-]{0,252}$') { throw 'Nom de poste invalide.' }
        if ($target -ne 'localhost') {
            $option = New-PSSessionOption -OpenTimeout 8000 -OperationTimeout 20000
            if ($request.Https) { $session = New-PSSession -ComputerName $target -UseSSL -Authentication Negotiate -SessionOption $option }
            else { $session = New-PSSession -ComputerName $target -Authentication Kerberos -SessionOption $option }
        }
        $before = Invoke-Target $probe
        $result = @{ State=$before.State; Version=$before.Version; Detail='Contrôle Windows : service et entrées MSI.' }
        if ($request.Mode -eq 'install') {
            if ($before.Present) { $result.Detail = 'Installation ignorée : agent déjà présent.' }
            else {
                $phase = 'Préparation'
                $stage = Invoke-Target $makeStage
                $before = Invoke-Target $probe
                if ($before.Present) { $result = @{ State=$before.State; Version=$before.Version; Detail='Installation ignorée : agent apparu pendant la préparation.' } }
                else {
                    $phase = 'Installation'
                    $code = Invoke-Target $install @($stage,[string]$request.Template)
                    $after = Invoke-Target $probe
                    $state = if ($code -ne 0) { 'Échec du script' } elseif (-not $after.Present) { 'Installation non confirmée' } else { $after.State }
                    $detail = "Code du script $code. État après installation : " + $after.State + '.'
                    $result = @{ State=$state; Version=$after.Version; Detail=$detail }
                }
            }
        }
} catch {
    $state = if ($phase -eq 'Installation') { 'Résultat à vérifier' } elseif ($phase -eq 'Préparation') { 'Préparation impossible' } else { 'Non vérifiable' }
    $result = @{ State=$state; Version=''; Detail=$phase + ' : ' + $_.Exception.Message }
} finally {
    if ($null -ne $stage) {
        try { Invoke-Target $cleanup @($stage) }
        catch { $result.Detail += ' Nettoyage temporaire à vérifier : ' + $stage }
    }
    if ($null -ne $session) { Remove-PSSession -Session $session -ErrorAction SilentlyContinue }
}
$result | ConvertTo-Json -Compress



