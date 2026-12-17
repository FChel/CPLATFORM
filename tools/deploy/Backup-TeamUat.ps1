[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^[1-9][0-9]{0,17}-1$')][string]$RunId)
$ErrorActionPreference = 'Stop'
if ($env:COMPUTERNAME -ne 'WARATAH') { throw 'Wrong backup target.' }
$bak = "D:\SQL\Backup\CPlatform-TeamUAT-$RunId.bak"
if (Test-Path -LiteralPath $bak) { throw 'Refusing to reuse a backup.' }
if ((Get-PSDrive D).Free -lt 8GB -or (Get-PSDrive C).Free -lt 5GB) { throw 'Insufficient backup headroom.' }
$c = [Data.SqlClient.SqlConnection]::new('Server=localhost,1433;Database=master;Integrated Security=SSPI;Encrypt=True;TrustServerCertificate=True;Application Name=CPLATFORM-UAT-Backup')
try {
    $c.Open()
    $q = $c.CreateCommand()
    $q.CommandTimeout = 300
    $null = $q.Parameters.Add('@dest',[Data.SqlDbType]::NVarChar,500)
    $q.Parameters['@dest'].Value = $bak
    $q.CommandText = 'BACKUP DATABASE [CPlatform] TO DISK=@dest WITH COPY_ONLY, COMPRESSION, CHECKSUM, STOP_ON_ERROR'
    $null = $q.ExecuteNonQuery()
    $q.CommandText = 'RESTORE VERIFYONLY FROM DISK=@dest WITH CHECKSUM, STOP_ON_ERROR'
    $null = $q.ExecuteNonQuery()
    if ((Get-Item -LiteralPath $bak).Length -lt 1) { throw 'Backup file missing.' }
    Write-Output "SQL BACKUP VERIFIED $RunId $bak"
} finally { $c.Dispose() }
