param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Commit)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/Check-Archive.ps1"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$baseline=Join-Path $Root "waratah-validation/$Commit.zip"
$zip=[IO.Compression.ZipFile]::OpenRead($baseline)
try {
    $reader=[IO.StreamReader]::new($zip.GetEntry('manifest.json').Open())
    try{$m=$reader.ReadToEnd()|ConvertFrom-Json}finally{$reader.Dispose()}
}finally{$zip.Dispose()}
[string[]]$rows=@($m.files|ForEach-Object {"$($_.path) $($_.sha256)"})
[Array]::Sort($rows,[StringComparer]::Ordinal)
$sha=[Security.Cryptography.SHA256]::Create()
try{$files=[BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($rows -join [char]10))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
$first=[pscustomobject]@{commit=$Commit;sqlSha256=$m.sqlSha256;fileCount=$rows.Length;filesSha256=$files}
$windows=Test-DeploymentArchive $baseline $first
$cross=Test-DeploymentArchive (Join-Path $Root "waratah-cross/$Commit.zip") $first
$windows,$cross | ConvertTo-Json -Depth 4
if ($env:GITHUB_OUTPUT) {
    foreach ($key in 'archive','filesSha256','sqlSha256','fileCount') {
        "$key=$($windows.$key)" | Add-Content -LiteralPath $env:GITHUB_OUTPUT -Encoding utf8
    }
}
