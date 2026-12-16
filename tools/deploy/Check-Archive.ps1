function Test-DeploymentArchive([string]$Path,$Expected) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive=[IO.Compression.ZipFile]::OpenRead($Path)
    $sha=[Security.Cryptography.SHA256]::Create()
    try {
        $entry=$archive.GetEntry('manifest.json')
        if(!$entry -or $entry.Length -gt 1MB){throw 'Missing or oversized manifest'}
        $reader=[IO.StreamReader]::new($entry.Open())
        try{$m=$reader.ReadToEnd()|ConvertFrom-Json}finally{$reader.Dispose()}
        if($m.schema -ne 1 -or $m.commit -cne $Expected.commit -or $m.sqlSha256 -cne $Expected.sqlSha256 -or
           @($m.files).Count -ne $Expected.fileCount -or $archive.Entries.Count -ne ($Expected.fileCount+1)){throw 'Package identity, SQL digest or count differs'}
        $seen=@{}
        [string[]]$lines=foreach($f in $m.files){
            $p=[string]$f.path
            if($p -cnotmatch '^[a-zA-Z0-9_./ -]+$' -or $p -match '(^|/)(\.{0,2}|web\.config|app_offline\.htm|App_Data|Database|uploads|evidence)(/|$)' -or $seen.ContainsKey($p)){throw 'Invalid managed path'}
            $seen[$p]=$true
            $e=$archive.GetEntry("app/$p")
            if(!$e -or $e.Length -gt 1GB){throw "Unexpected entry $p"}
            $stream=$e.Open()
            try{$h=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','').ToLowerInvariant()}finally{$stream.Dispose()}
            if($h -cne $f.sha256){throw "Managed file differs: $p"}
            "$p $h"
        }
        [Array]::Sort($lines,[StringComparer]::Ordinal)
        $digest=[BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($lines -join [char]10))).Replace('-','').ToLowerInvariant()
        if($digest -cne $Expected.filesSha256){throw 'Managed fingerprint differs'}
        [pscustomobject]@{commit=$m.commit;sqlSha256=$m.sqlSha256;filesSha256=$digest;fileCount=$lines.Length;archive=(Get-FileHash -LiteralPath $Path).Hash.ToLowerInvariant()}
    } finally {$archive.Dispose();$sha.Dispose()}
}
