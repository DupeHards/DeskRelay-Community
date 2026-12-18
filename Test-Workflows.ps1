$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$app = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'DeskRelay.exe')))
if ($app.GetManifestResourceNames() -match 'glpi' -or $app.GetType('GlpiAgentEngine')) { throw 'Unexpected agent' }
$dir = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
try {
    $root = $dir.FullName
    $session = [AuditStore]::Create($root,'Sample')
    $machine = [AuditMachine]@{Key='test';Name='PC-Test';Site='Lab';CapturedUtc=[datetime]::UtcNow;Hardware=[NetworkScanDevice]::new()}
    $machine.Issues.Add('Partial sample')
    $session = [AuditStore]::Add($root,$session.Id,$machine)
    $session = [AuditStore]::Add($root,$session.Id,$machine)
    if ($session.Machines.Count -ne 1 -or $session.Machines[0].Issues.Count -ne 1) {throw 'Audit duplicate'}
    $output = Join-Path $root 'report.xlsx'
    try {
        $null = [AuditStore]::Finish($root,$session.Id,$output,[AuditSession]::new())
        throw 'New partial result accepted without review'
    } catch [InvalidOperationException] {}
    if (Test-Path $output) { throw 'Unexpected report' }
    $session = [AuditStore]::Finish($root,$session.Id,$output,$session)
    $book = [IO.Compression.ZipFile]::OpenRead($output)
    try {
        if (!$session.ClosedUtc -or !$book.GetEntry('xl/workbook.xml')) {throw 'Invalid audit'}
        foreach ($entry in $book.Entries | Where-Object FullName -like '*.xml') {
            $reader = [IO.StreamReader]::new($entry.Open())
            try { $null = [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
        }
    } finally { $book.Dispose() }
    'OK - audit resume, duplicate prevention, workbook XML'
    $token = [Threading.CancellationToken]::None
    $secret = [guid]::NewGuid().ToString()
    $archive = Join-Path $root 'sample.deskrelaymig'
    $source = Join-Path $root 'input.txt'
    [IO.File]::WriteAllText($source,'test')
    $file = Get-Item $source
    $id = [guid]::NewGuid().ToString('N')
    $plan = [UserMigrationManifest]@{Version=1;Computer='Sample';CreatedUtc=[datetime]::UtcNow.ToString('o');Issues=[Collections.Generic.List[string]]::new()}
    $plan.Profiles=[Collections.Generic.List[UserMigrationProfile]]::new()
    $plan.Profiles.Add([UserMigrationProfile]@{Id='1';Name='Sample';Root=$root})
    $plan.Folders=[Collections.Generic.List[UserMigrationFolder]]::new()
    $plan.Folders.Add([UserMigrationFolder]@{Id=$id;ProfileId='1';Kind='Custom';Label='Test'})
    $plan.Files=[Collections.Generic.List[UserMigrationFile]]::new()
    $plan.Files.Add([UserMigrationFile]@{FolderId=$id;Relative='restored.txt';Length=$file.Length;ModifiedUtc=$file.LastWriteTimeUtc.Ticks;Source=$source})
    $preview = [MigrationPlan]::Describe($plan)
    if ($preview.Files -ne 1 -or $preview.Bytes -ne 4 -or $preview.RequiredBytes -ne 16777224) {throw 'Bad estimate'}
    $result = [UserMigrationEngine]::Backup($plan,$archive,$secret,$token,$null)
    if ($result.Copied -ne 1) {throw 'Backup failed'}
    $opened = [UserMigrationEngine]::OpenArchive($archive,$secret,$token,$null)
    try {
        $targets = [Collections.Generic.Dictionary[string,string]]::new()
        $targets.Add($id,$root)
        $result = [UserMigrationEngine]::Restore($opened,$targets,$token,$null)
        $dest = Join-Path $root 'restored.txt'
        if ($result.Copied -ne 1 -or (Get-FileHash $dest).Hash -ne (Get-FileHash $source).Hash) {throw 'Restore mismatch'}
        $repeat = [UserMigrationEngine]::Restore($opened,$targets,$token,$null)
        if ($repeat.Identical -ne 1 -or $repeat.Conflicts -ne 0 -or $repeat.Copied -ne 0) {throw 'Resume error'}
        [IO.File]::WriteAllText($dest,'keep')
        $again = [UserMigrationEngine]::Restore($opened,$targets,$token,$null)
        if ($again.Conflicts -ne 1 -or $again.Identical -ne 0 -or [IO.File]::ReadAllText($dest) -ne 'keep') {throw 'Conflict handling failed'}
    } finally { $opened.Dispose() }
    $bytes = [IO.File]::ReadAllBytes($archive)
    try {
        $bad = [UserMigrationEngine]::OpenArchive($archive,'incorrect-password',$token,$null)
        $bad.Dispose()
        throw 'Incorrect password accepted'
    } catch [Security.Cryptography.CryptographicException] {}
    [IO.File]::WriteAllBytes($archive,[byte[]]$bytes[0..30])
    try {
        $bad = [UserMigrationEngine]::OpenArchive($archive,$secret,$token,$null)
        $bad.Dispose()
        throw 'Truncated archive accepted'
    } catch [IO.IOException] {}
    $bytes[65] = $bytes[65] -bxor 1
    [IO.File]::WriteAllBytes($archive,$bytes)
    try {
        $bad = [UserMigrationEngine]::OpenArchive($archive,$secret,$token,$null)
        $bad.Dispose()
        throw 'Corrupt archive accepted'
    } catch [Security.Cryptography.CryptographicException] {}
    'OK - encrypted backup, restore, existing files and tamper detection'
} finally {
    Get-ChildItem -LiteralPath $dir.FullName -File | Remove-Item
    [IO.Directory]::Delete($dir.FullName)
}
