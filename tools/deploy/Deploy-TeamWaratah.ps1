[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string]$Commit,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{64}$')][string]$PackageSha256,
    [Parameter(Mandatory)][ValidatePattern('^[0-9]+-[0-9]+$')][string]$RunId,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{40}$')][string]$Predecessor,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{64}$')][string]$Files,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{64}$')][string]$Sql,
    [Parameter(Mandatory)][ValidateRange(1,99999)][int]$Count,
    [Parameter(Mandatory)][ValidateSet('166097141','226618065','336918593')][string]$Actor,
    [Parameter(Mandatory)][ValidatePattern('^[1-9][0-9]{0,9}$')][string]$PullRequest,
    [Parameter(Mandatory)][ValidatePattern('^[1-9][0-9]{0,17}$')][string]$Validation,
    [string]$ConfigPath = 'C:\ProgramData\CPLATFORM-Deploy\config.json'
)
. "$PSScriptRoot/Waratah.Common.ps1"
Import-Module WebAdministration
$config = Get-Content -LiteralPath $ConfigPath -Raw | ConvertFrom-Json
$root = [IO.Path]::GetFullPath($config.applicationPath).TrimEnd('\')
$state = [IO.Path]::GetFullPath((Split-Path $ConfigPath))
if ($state.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Deployment state must be outside IIS.' }
if ($RunId -cnotmatch '^[1-9][0-9]{0,17}-1$') { throw 'A fresh first attempt is required.' }
if ($config.siteName -cne 'CPLATFORM' -or $config.applicationPool -cne 'CPLATFORM') { throw 'Unexpected IIS site.' }
# The fixed SSM document receives these values from the authorised workflow only.
$permit = [ordered]@{
    Run=$RunId; Commit=$Commit; Predecessor=$Predecessor; Package=$PackageSha256
    Sql=$Sql; Files=$Files; Count=$Count; ActorId=$Actor; PullRequest=$PullRequest
    Validation=$Validation; UntilUtcTicks=[DateTimeOffset]::UtcNow.AddMinutes(15).UtcTicks
}
function Get-PlanDigest {
    $json = $permit | ConvertTo-Json -Compress
    $hasher = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($hasher.ComputeHash([Text.Encoding]::UTF8.GetBytes($json))).Replace('-','').ToLowerInvariant() }
    finally { $hasher.Dispose() }
}
$plan = Get-PlanDigest
function Assert-ActivationDeadline {
    if ($plan -cne (Get-PlanDigest) -or [DateTimeOffset]::UtcNow.UtcTicks -ge $permit.UntilUtcTicks) {
        throw 'The activation plan changed or expired.'
    }
}
function Assert-LiveState {
    foreach ($record in $records) {
        $path = Get-SafePath $root $record.path
        if ($record.existed) {
            if ((Get-FileHash -LiteralPath $path).Hash -ne $record.sha256) { throw "Managed file changed: $($record.path)" }
        } elseif (Test-Path -LiteralPath $path) { throw "Unmanaged collision: $($record.path)" }
    }
    $baseline = Get-Content -LiteralPath (Join-Path $state 'database-baseline.json') -Raw | ConvertFrom-Json
    if ($baseline.sqlSha256 -cne $permit.Sql) { throw 'SQL baseline changed while validating.' }
}
Assert-ActivationDeadline
$site = Get-Website -Name $config.siteName
if ([IO.Path]::GetFullPath([Environment]::ExpandEnvironmentVariables($site.PhysicalPath)).TrimEnd('\') -ne $root -or $site.ApplicationPool -ne $config.applicationPool) { throw 'Live IIS target differs from approved configuration.' }
if ($site.State -ne 'Started' -or (Get-WebAppPoolState -Name $config.applicationPool).Value -ne 'Started') { throw 'Site and pool must be running before deployment.' }
$null = Get-SafePath $root 'web.config'
$lock = [IO.File]::Open((Join-Path $state 'deploy.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
try {
    $pending = Join-Path $state 'pending.json'
    if (Test-Path -LiteralPath $pending) { throw 'An interrupted deployment requires administrator recovery; see pending.json.' }
    $offline = Get-SafePath $root 'app_offline.htm'
    if (Test-Path -LiteralPath $offline) { throw 'Existing app_offline.htm: refusing to interfere with maintenance.' }
    $work = Get-SafePath $state "runs/$RunId"
    if (Test-Path -LiteralPath $work) { throw 'Run directory already exists; use a new workflow attempt.' }
    New-Item -ItemType Directory -Path $work -Force | Out-Null
    $zip = Join-Path $work 'package.zip'
    Read-S3Object -BucketName $config.bucket -Key "releases/$Commit/$RunId.zip" -File $zip -Region $config.region | Out-Null
    if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant() -cne $PackageSha256) { throw 'Downloaded package checksum mismatch.' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $release = Join-Path $work 'release'
    New-Item -ItemType Directory -Path $release | Out-Null
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $entries = @{}
        [long]$total = 0
        foreach ($entry in $archive.Entries) {
            $name = $entry.FullName
            if ($name -eq 'manifest.json') { }
            elseif ($name.StartsWith('app/') -and (Test-ApplicationPath $name.Substring(4))) { }
            else { throw "Unexpected ZIP entry: $name" }
            if ($entries.ContainsKey($name)) { throw 'Duplicate ZIP entry.' }
            $entries[$name] = $true
            $total += $entry.Length
            if ($total -gt 1GB) { throw 'Expanded package exceeds 1 GB.' }
            $target = Get-SafePath $release $name
            New-Item -ItemType Directory -Path (Split-Path $target) -Force | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target, $false)
        }
    } finally { $archive.Dispose() }
    $manifest = Read-ReleaseManifest $release $Commit
    [string[]]$manifestLines = @($manifest.files | ForEach-Object { "$($_.path) $($_.sha256)" })
    [Array]::Sort($manifestLines,[StringComparer]::Ordinal)
    $digestAlgorithm = [Security.Cryptography.SHA256]::Create()
    try { $approvedFingerprint = [BitConverter]::ToString($digestAlgorithm.ComputeHash([Text.Encoding]::UTF8.GetBytes($manifestLines -join [char]10))).Replace('-','').ToLowerInvariant() }
    finally { $digestAlgorithm.Dispose() }
    if ($permit.Sql -cne $manifest.sqlSha256 -or $permit.Count -ne $manifestLines.Count -or $permit.Files -cne $approvedFingerprint) {
        throw 'Activation package differs from the validated manifest.'
    }
    $database = Get-Content -LiteralPath (Join-Path $state 'database-baseline.json') -Raw | ConvertFrom-Json
    if ($database.sqlSha256 -cne $manifest.sqlSha256) { throw 'SQL source changed. Apply/review migrations and record the approved SQL digest before deploying.' }
    $currentPath = Join-Path $state 'current.json'
    $previous = $null
    $affected = @($manifest.files.path)
    if (Test-Path -LiteralPath $currentPath) {
        $previous = Get-Content -LiteralPath $currentPath -Raw | ConvertFrom-Json
        $affected += @($previous.files.path)
    }
    if (!$previous -or $previous.commit -cne $permit.Predecessor) { throw 'Activation predecessor differs from the approved release.' }
    # Recover the one known drifted release only when ALL incoming and live bytes match the
    # independently recorded inventory. Preserve its original manifest in the run directory.
    $adopt = $previous.commit -ceq '4b34ca0bde3ba7e0527a1ba9b93571273308cf99'
    if ($adopt) {
        if ($approvedFingerprint -cne '6f197d26e8c652fef0ee2ea20a5afa9cd3c1111376aa15bcbe7d878c12334b72' -or
            $manifestLines.Count -ne 273 -or $previous.files.Count -ne 273) { throw 'Unexpected reconciliation payload.' }
        Copy-Item -LiteralPath $currentPath -Destination (Join-Path $work 'pre-reconciliation.json')
        $priorPaths = @{}
        foreach ($f in $previous.files) { $priorPaths.Add($f.path,$true) }
        foreach ($f in $manifest.files) { if (!$priorPaths.ContainsKey($f.path)) { throw 'Inventory differs.' } }
        $previous.files = $manifest.files
    }
    $known = @{}
    foreach ($f in $previous.files) { $known.Add($f.path,$f.sha256) }
    $affected = @($affected | Sort-Object -Unique)
    $backup = Join-Path $work 'backup'
    New-Item -ItemType Directory -Path $backup | Out-Null
    $records = @()
    foreach ($path in $affected) {
        if (-not (Test-ApplicationPath $path)) { throw "Protected path in deployment state: $path" }
        $target = Get-SafePath $root $path
        $records += @{ path = $path; existed = $known.ContainsKey($path); sha256 = $known[$path] }
    }
    $configHashes = @{}
    foreach ($file in Get-ChildItem -LiteralPath $root -Recurse -File -Force | Where-Object { $_.Name -ieq 'web.config' -or $_.Extension -ieq '.udl' }) {
        $configHashes[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName).Hash
    }
    # Baseline health must pass before any application files are changed.
    & "$PSScriptRoot/Test-Waratah.ps1" -BaseUrl $config.baseUrl -HostHeader $config.hostHeader -Checks $config.checks -Attempts 2
    Assert-ActivationDeadline
    Assert-LiveState
    Write-JsonFile @{ Plan=$plan; Approval=$permit } (Join-Path $work 'activation.json')
    & "$PSScriptRoot/Backup-TeamUat.ps1" -RunId $RunId
    Assert-ActivationDeadline
    Assert-LiveState
    if ($adopt) {
        # No file writes or pool recycle on the one-time, byte-identical release.
        foreach ($record in $records) {
            $destination = Get-SafePath $backup $record.path
            New-Item -ItemType Directory -Path (Split-Path $destination) -Force | Out-Null
            Copy-Item -LiteralPath (Get-SafePath $root $record.path) -Destination $destination
            if ((Get-FileHash -LiteralPath $destination).Hash -ne $record.sha256) { throw 'File backup mismatch.' }
        }
        & "$PSScriptRoot/Test-Waratah.ps1" -BaseUrl $config.baseUrl -HostHeader $config.hostHeader -Checks $config.checks
        Assert-LiveState
        foreach ($path in $configHashes.Keys) {
            if ((Get-FileHash -LiteralPath $path).Hash -ne $configHashes[$path]) { throw 'Configuration changed.' }
        }
        Assert-ActivationDeadline
        Write-JsonFile @{ runId=$RunId; commit=$Commit; previous=$previous; files=$records; backup=$backup; phase='reconciled' } (Join-Path $work 'transaction.json')
        Write-JsonFile $manifest $currentPath
        Write-Output "DEPLOYED commit=$Commit run=$RunId backup=$backup reconciled without file replacement"
        return
    }
    Write-JsonFile @{ runId = $RunId; commit = $Commit; previous = $previous; files = $records; backup = $backup; phase = 'stopping' } $pending
    $backupComplete = $false
    $mutationStarted = $false
    try {
        [IO.File]::WriteAllText($offline, '<html><body>CPLATFORM maintenance in progress.</body></html>')
        Stop-WebAppPool -Name $config.applicationPool
        $deadline = (Get-Date).AddSeconds(60)
        while ((Get-WebAppPoolState -Name $config.applicationPool).Value -ne 'Stopped') {
            if ((Get-Date) -gt $deadline) { throw 'Application pool did not stop.' }
            Start-Sleep -Seconds 1
        }
        foreach ($record in $records) {
            if ($record.existed) {
                $destination = Get-SafePath $backup $record.path
                New-Item -ItemType Directory -Path (Split-Path $destination) -Force | Out-Null
                Copy-Item -LiteralPath (Get-SafePath $root $record.path) -Destination $destination
            }
        }
        foreach ($record in $records) {
            if ($record.existed -and (Get-FileHash -LiteralPath (Get-SafePath $backup $record.path)).Hash -ne $record.sha256) {
                throw "File backup mismatch: $($record.path)"
            }
        }
        Assert-LiveState
        Assert-ActivationDeadline
        $backupComplete = $true
        Write-JsonFile @{ runId = $RunId; commit = $Commit; previous = $previous; files = $records; backup = $backup; phase = 'copying' } $pending
        $mutationStarted = $true
        $newPaths = @{}
        foreach ($entry in $manifest.files) {
            $newPaths[$entry.path] = $true
            $destination = Get-SafePath $root $entry.path
            New-Item -ItemType Directory -Path (Split-Path $destination) -Force | Out-Null
            Copy-Item -LiteralPath (Get-SafePath (Join-Path $release 'app') $entry.path) -Destination $destination -Force
            if ((Get-FileHash -LiteralPath $destination).Hash.ToLowerInvariant() -cne $entry.sha256) { throw "Deployed hash mismatch: $($entry.path)" }
        }
        foreach ($record in $records) {
            if (-not $newPaths.ContainsKey($record.path) -and $record.existed) { Remove-Item -LiteralPath (Get-SafePath $root $record.path) -Force }
        }
        foreach ($path in $configHashes.Keys) {
            if ((Get-FileHash -LiteralPath $path).Hash -ne $configHashes[$path]) { throw 'Server configuration changed during deployment.' }
        }
        Remove-Item -LiteralPath $offline -Force
        Start-WebAppPool -Name $config.applicationPool
        & "$PSScriptRoot/Test-Waratah.ps1" -BaseUrl $config.baseUrl -HostHeader $config.hostHeader -Checks $config.checks
        Write-JsonFile $manifest $currentPath
        Copy-Item -LiteralPath $pending -Destination (Join-Path $work 'transaction.json')
        Remove-Item -LiteralPath $pending
        Write-Output "DEPLOYED commit=$Commit run=$RunId backup=$backup"
    } catch {
        $deploymentError = $_
        try {
            if ($mutationStarted -and $backupComplete) {
                [IO.File]::WriteAllText($offline, '<html><body>CPLATFORM rollback in progress.</body></html>')
                if ((Get-WebAppPoolState -Name $config.applicationPool).Value -ne 'Stopped') { Stop-WebAppPool -Name $config.applicationPool }
                $deadline = (Get-Date).AddSeconds(60)
                while ((Get-WebAppPoolState -Name $config.applicationPool).Value -ne 'Stopped') {
                    if ((Get-Date) -gt $deadline) { throw 'Pool did not stop for rollback.' }
                    Start-Sleep -Seconds 1
                }
                foreach ($record in $records) {
                    $destination = Get-SafePath $root $record.path
                    if ($record.existed) { Copy-Item -LiteralPath (Get-SafePath $backup $record.path) -Destination $destination -Force }
                    elseif (Test-Path -LiteralPath $destination) { Remove-Item -LiteralPath $destination -Force }
                }
            }
            if (Test-Path -LiteralPath $offline) { Remove-Item -LiteralPath $offline -Force }
            if ((Get-WebAppPoolState -Name $config.applicationPool).Value -ne 'Started') { Start-WebAppPool -Name $config.applicationPool }
            Assert-LiveState
            & "$PSScriptRoot/Test-Waratah.ps1" -BaseUrl $config.baseUrl -HostHeader $config.hostHeader -Checks $config.checks
            if ($null -ne $previous) { Write-JsonFile $previous $currentPath }
            elseif (Test-Path -LiteralPath $currentPath) { Remove-Item -LiteralPath $currentPath }
            Copy-Item -LiteralPath $pending -Destination (Join-Path $work 'rolled-back.json')
            Remove-Item -LiteralPath $pending
        } catch { throw "Deployment failed: $deploymentError. Recovery failed: $_. Preserve pending.json and recover manually." }
        throw "Deployment failed and previous files restored: $deploymentError"
    }
} finally { $lock.Dispose() }
