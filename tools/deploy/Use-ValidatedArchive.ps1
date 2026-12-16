[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/Waratah.Common.ps1"
. "$PSScriptRoot/ValidatedArchive.ps1"
if($env:APPROVED_ARCHIVE -cnotmatch '^[a-f0-9]{64}$' -or $env:GITHUB_RUN_ATTEMPT -cne '1'){throw 'Missing archive approval or repeated attempt'}
$zip=Receive-ValidatedArchive $env:GITHUB_SHA $env:VALIDATION_RUN $OutputDirectory
$hash=(Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant()
if($hash -cne $env:APPROVED_ARCHIVE){throw 'ZIP differs from the exact archive checked before suspension'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$a=[IO.Compression.ZipFile]::OpenRead($zip)
try {
    $reader=[IO.StreamReader]::new($a.GetEntry('manifest.json').Open())
    try{$manifest=$reader.ReadToEnd()|ConvertFrom-Json}finally{$reader.Dispose()}
}finally{$a.Dispose()}
if($manifest.commit -cne $env:GITHUB_SHA){throw 'Unexpected deployment commit'}
Write-JsonFile @{commit=$env:GITHUB_SHA;package=$zip;sha256=$hash;sqlSha256=$manifest.sqlSha256;files=@($manifest.files).Count} (Join-Path $OutputDirectory 'package.json')
Write-Host "Using validated archive $hash without rebuilding."
