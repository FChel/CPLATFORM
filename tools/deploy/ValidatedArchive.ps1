function Receive-ValidatedArchive([string]$Commit,[string]$Run,[string]$Folder) {
    if($Commit -cnotmatch '^[0-9a-f]{40}$' -or $Run -cnotmatch '^[1-9]\d*$'){throw 'Invalid validation identity'}
    $repository='FChel/CPLATFORM'
    $raw=& gh api --hostname github.com "repos/$repository/actions/runs/$Run"
    if($LASTEXITCODE){throw 'Cannot validate artifact origin'}
    $v=$raw|ConvertFrom-Json
    if([string]$v.id -cne $Run -or $v.head_sha -cne $Commit -or $v.head_branch -cne 'uat' -or $v.event -cne 'push' -or
       $v.status -cne 'completed' -or $v.conclusion -cne 'success' -or $v.path -cne '.github/workflows/validate-waratah.yml' -or
       [string]$v.run_attempt -cnotmatch '^[1-9]\d*$'){throw 'Require successful validation of this exact uat push'}
    $dest=Join-Path $Folder ('validated-'+[guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $dest -ErrorAction Stop|Out-Null
    $name="waratah-$Commit-$($v.run_attempt)"
    & gh run download $Run --repo "github.com/$repository" --name $name --dir $dest | Out-Host
    if($LASTEXITCODE){throw 'Validated archive unavailable. Do not rebuild during deployment.'}
    $zip=Join-Path $dest "$Commit.zip"
    if(!(Test-Path -LiteralPath $zip -PathType Leaf) -or @(Get-ChildItem -LiteralPath $dest -Force).Count -ne 1){throw 'Unexpected artifact contents'}
    $zip
}
