# PR-only exercise. No deployment job, environment, OIDC or AWS credentials.
$ErrorActionPreference='Stop'
$branch='codex/norm-ar04-fingerprint-validation'
if($env:GITHUB_EVENT_NAME -cne 'pull_request' -or $env:GITHUB_HEAD_REF -cne $branch -or $env:GITHUB_BASE_REF -cne 'uat' -or
   $env:AWS_ACCESS_KEY_ID -or $env:AWS_SECRET_ACCESS_KEY -or $env:AWS_SESSION_TOKEN -or $env:ACTIONS_ID_TOKEN_REQUEST_URL){throw 'Unexpected validation context'}
$head=(git rev-parse HEAD).Trim()
if($head -cne $env:REVIEW_HEAD -or $head -cnotmatch '^[0-9a-f]{40}$'){throw 'PR checkout differs'}
$api='repos/FChel/CPLATFORM/actions/workflows/validate-waratah.yml'
for($i=0;$i -lt 55;$i++){
    $json=& gh api "$api/runs?event=push&head_sha=$head&per_page=10"
    if($LASTEXITCODE){throw 'Cannot inspect validation runs'}
    $run=($json|ConvertFrom-Json).workflow_runs|Where-Object {$_.head_branch -ceq $branch -and $_.head_sha -ceq $head}|Sort-Object run_number -Descending|Select-Object -First 1
    if($run.status -ceq 'completed'){break}
    Start-Sleep -Seconds 10
}
if(!$run -or $run.status -cne 'completed' -or $run.conclusion -cne 'success'){throw 'No successful exact validation branch push'}
Write-Host "Validated push $($run.html_url) at $head. No OIDC access, deployment environment or AWS credentials."
& gh --version
$env:VALIDATION_RUN=[string]$run.id
$env:GITHUB_SHA=$head
$work=Join-Path $env:RUNNER_TEMP 'artifact-rehearsal'
New-Item -ItemType Directory -Path $work|Out-Null
. "$PSScriptRoot/ValidatedArchive.ps1"
try {
    $null=Receive-ValidatedArchive $head $env:VALIDATION_RUN $work
    throw 'Real release filter allowed a non-uat build'
} catch {
    if($_.Exception.Message -cne 'Require successful validation of this exact uat push'){throw}
    Write-Host 'PASS unchanged release selector rejected this branch.'
}
# Change only the allowed source ref in a throwaway test copy. All run metadata comes from GitHub.
Copy-Item "$PSScriptRoot/Use-ValidatedArchive.ps1","$PSScriptRoot/Waratah.Common.ps1" $work
$source=[IO.File]::ReadAllText("$PSScriptRoot/ValidatedArchive.ps1")
if(([regex]::Matches($source,"'uat'")).Count -ne 1){throw 'Review source filter first'}
[IO.File]::WriteAllText("$work/ValidatedArchive.ps1",$source.Replace("'uat'","'$branch'"))
. "$work/ValidatedArchive.ps1"
. "$PSScriptRoot/Check-Archive.ps1"
$zip=Receive-ValidatedArchive $head $env:VALIDATION_RUN $work
$expected=[pscustomobject]@{commit=$head;sqlSha256='db584aabd445401a7fd3c57c5c2214174b8dc6a8af3ceb55bf33aae8449fddb8';fileCount=273;filesSha256='0d0653af1fcb552ca1c0a65e819b817721adf40481418bf4564ca23510cac0aa'}
$verified=Test-DeploymentArchive $zip $expected
$verified|ConvertTo-Json
$other=Test-DeploymentArchive "$env:RUNNER_TEMP/waratah-cross/$head.zip" $expected
if($other.archive -ceq $verified.archive){throw 'Negative case requires a different ZIP'}
# The two archives are genuine independent builds of the same source.
$env:APPROVED_ARCHIVE=$other.archive
Write-Host "Negative control expects the independent pwsh ZIP $($other.archive)"
try{
    & "$work/Use-ValidatedArchive.ps1" -OutputDirectory "$work/mismatch"
    throw 'Unexpected arrival at role assumption boundary'
}catch{
    if($_.Exception.Message -cne 'ZIP differs from the exact archive checked before suspension'){throw}
    if(Test-Path "$work/mismatch/package.json"){throw 'Unexpected package handoff'}
    Write-Host "PASS pre-role rejection: $($_.Exception.Message). No package handoff."
}
$env:APPROVED_ARCHIVE=$verified.archive
& "$work/Use-ValidatedArchive.ps1" -OutputDirectory "$work/match"
$info=Get-Content "$work/match/package.json" -Raw|ConvertFrom-Json
if($info.commit -cne $head -or $info.sha256 -cne $verified.archive -or (Get-FileHash $info.package).Hash -ine $verified.archive){throw 'Retrieval changed bytes'}
Write-Host 'PASS exact approved bytes retrieved. Stopping at the role assumption boundary.'
