$ErrorActionPreference='Stop'
Set-Location (Resolve-Path "$PSScriptRoot\../../..")
$out="$PSScriptRoot\local"
New-Item -ItemType Directory -Force $out|Out-Null
$env:TEMP=$out
$env:TMP=$out
$src=Get-ChildItem App_Code -File |Where-Object Name -Match '^(NORM.*|StatementEngine|ErpTrialBalanceImporter|RomanTrialBalanceImporter|NihracsTrialBalanceImporter)\.cs$'
$refs=Get-ChildItem bin -Filter '*.dll'|ForEach-Object {"/r:$($_.FullName)"}
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /codepage:65001 /target:exe "/out:$out\Check.exe" /r:System.Xml.Linq.dll /r:System.Configuration.dll /r:System.Data.dll /r:System.Data.DataSetExtensions.dll /r:System.Web.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll @refs @($src.FullName) NORM\NORM_Statements.aspx.cs NORM\NORM_Reporting.aspx.cs "$PSScriptRoot\Check.cs"
if($LASTEXITCODE){throw "C# build failed"}
& "$out\Check.exe"
if($LASTEXITCODE){throw "C# assertions failed"}
foreach($file in 'js/norm-narrative.js','js/norm.js','js/norm-publication.js'){
 if(Test-Path $file){node --check $file;if($LASTEXITCODE){throw $file}}
}
if(Test-Path "$PSScriptRoot\Check.cjs"){node "$PSScriptRoot\Check.cjs";if($LASTEXITCODE){throw 'Node tests failed'}}
