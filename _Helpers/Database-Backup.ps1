# LOCAL: backs up the dev database (and media) into a folder, same file format as on the server.
# Usage: drop a target folder onto Database-Backup.bat, or double click it
[CmdletBinding()]
param([string] $TargetDir)

. (Join-Path $PSScriptRoot 'Database-Common.ps1')

$defaultDir = $config['BACKUP_DIR']
if (-not $defaultDir) { $defaultDir = Join-Path $env:USERPROFILE "Backups\$Name" }

if (-not $TargetDir) {
    $TargetDir = Read-FilePath -Prompt "Target folder [$defaultDir]"
    if (-not $TargetDir) { $TargetDir = $defaultDir }
}

New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
$TargetDir = (Resolve-Path -LiteralPath $TargetDir).Path

$timestamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$dbFile = Join-Path $TargetDir "${App}_$timestamp.sql.gz"
$container = Start-Database

Write-Host '=== Running database backup ==='
docker exec $container pg_dump -U $App -Z 6 -f /tmp/backup.sql.gz $App
Assert-ExitCode 'pg_dump'
docker cp "${container}:/tmp/backup.sql.gz" $dbFile
Assert-ExitCode 'Copying the dump'
docker exec $container rm -f /tmp/backup.sql.gz
Write-Host "    $dbFile"

if ($HasMedia) {
    $mediaDir = Get-MediaDir

    if (-not $mediaDir -or -not (Test-Path -LiteralPath $mediaDir)) {
        Write-Warning "Media folder not found, media is NOT part of this backup. Set MEDIA_DIR in database.conf."
    }
    else {
        Write-Host '=== Running media backup ==='
        $mediaFile = Join-Path $TargetDir "${App}-media_$timestamp.tar.gz"
        $staging = New-TempDir

        try {
            # The archive needs a top-level 'media' folder, whatever the local folder is called
            $stagedMedia = Join-Path $staging 'media'
            New-Item -ItemType Directory -Path $stagedMedia | Out-Null
            Get-ChildItem -LiteralPath $mediaDir -Force |
                Copy-Item -Destination $stagedMedia -Recurse -Force

            & tar.exe -czf $mediaFile -C $staging media
            Assert-ExitCode 'tar'
            Write-Host "    $mediaFile"
        }
        finally { Remove-Item -LiteralPath $staging -Recurse -Force }
    }
}

Write-Host '=== Done ==='
