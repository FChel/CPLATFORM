# Build a NORM-only package on a GitHub-hosted Windows runner without AWS credentials.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
$commit=(git rev-parse HEAD).Trim()
if ($LASTEXITCODE -or $commit -cnotmatch '^[a-f0-9]{40}$' -or ($commit -cne $env:SOURCE_SHA)){throw 'Unexpected source revision.'}
$sqlTree=(git rev-parse HEAD:sql).Trim()
if ($LASTEXITCODE -or $sqlTree -cnotmatch '^[a-f0-9]{40}$'){throw 'Missing SQL source.'}
$allowed='^(App_Code/(NORM[A-Za-z0-9_-]*|StatementEngine|NihracsTrialBalanceImporter|RomanTrialBalanceImporter|ErpTrialBalanceImporter)\.cs|NORM/[A-Za-z0-9_-]+\.(aspx(\.cs)?|ashx|ascx|master)|bin/[A-Za-z0-9_.-]+\.dll|(css|images|js)/([A-Za-z0-9_-][A-Za-z0-9_. -]*/)*[A-Za-z0-9_-][A-Za-z0-9_. -]*\.(css|js|png|ico|jpg|gif|svg))$'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root=[IO.Path]::GetFullPath($OutputDirectory)
$stage=Join-Path $root 'stage'
$www=Join-Path $stage 'app'
if(Test-Path -LiteralPath $stage){throw 'Use an empty build directory.'}
$null=New-Item -ItemType Directory -Path $www -Force
$raw=Join-Path $root 'source.zip'
git archive --format=zip "--output=$raw" $commit -- App_Code NORM bin css images js
if($LASTEXITCODE){throw 'Could not export source.'}
$archive=[IO.Compression.ZipFile]::OpenRead($raw)
$files=@()
try{
 foreach($entry in $archive.Entries){
  $rel=$entry.FullName
  if($rel -cnotmatch $allowed){continue}
  if($rel.Contains('..') -or $rel -match '[. ]/' -or $rel.Length -gt 155 -or $rel -in $files.path){throw "Unsafe file $rel"}
  $file=Join-Path $www $rel
  $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
  [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$file,$false)
  $files+=[pscustomobject]@{path=$rel;sha256=(Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant()}
 }
}finally{$archive.Dispose()}
if($files.Count -lt 90 -or 'NORM/NORM_Statements.aspx' -cnotin $files.path){throw 'Incomplete NORM application.'}
# Keep the visitor copy compatible with the read-only reporting transformation on BANKSIA.
$report=[IO.File]::ReadAllText("$www\NORM\NORM_Reporting.aspx.cs")
$presenterOnly=@(
 'NORMStatementEnhancements.EnsureRunTemplates(SelectedRunId, NORMHelper.CurrentUserId());',
 'NORMStatementEnhancements.EnsureBudgetTemplates(SelectedRunId, SelectedReleaseId, NORMHelper.CurrentUserId());',
 'NORMReportingFramework.EnsureWorkflow(SelectedRunId, NORMHelper.CurrentUserId());'
)
foreach($line in $presenterOnly){
 if([regex]::Matches($report,[regex]::Escape($line)).Count -ne 1){throw 'Review the BANKSIA read-only visitor adaptation before publishing this version.'}
}
$utf8=New-Object Text.UTF8Encoding($false)
$manifest=@{schema=1;owner='hsra';commit=$commit;sqlTree=$sqlTree;files=$files}
[IO.File]::WriteAllText("$stage\manifest.json",($manifest|ConvertTo-Json -Depth 5 -Compress),$utf8)
$zip="$root\norm.zip"
$out=[IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Create)
try{
 foreach($name in @('manifest.json')+@($files|ForEach-Object {"app/$($_.path)"})){
  $null=[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($out,(Join-Path $stage $name),$name)
 }
}finally{$out.Dispose()}
[IO.File]::WriteAllText("$www\web.config",'<configuration><system.web><compilation debug="false" targetFramework="4.8"/><httpRuntime targetFramework="4.8"/></system.web></configuration>')
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\aspnet_compiler.exe" -v / -p $www "$root\compiled"
if($LASTEXITCODE){throw 'NORM compilation failed.'}
"Compiled $($files.Count) NORM files at $commit. SQL tree $sqlTree. No SQL or site configuration packaged."
if ($LASTEXITCODE) { throw 'Compilation error' }
$hash=(Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant()
"archive=$hash" | Add-Content -Path $env:GITHUB_OUTPUT -Encoding ascii
"HSRA package $commit with $($files.Count) files and SQL tree $sqlTree" | Add-Content -Path $env:GITHUB_STEP_SUMMARY -Encoding ascii
