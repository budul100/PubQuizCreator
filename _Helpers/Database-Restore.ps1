# LOCAL: restores a backup (from the server or from Database-Backup) into the dev database.
# Usage: drop the .sql.gz (and the media .tar.gz) onto Database-Restore.bat, or double click it
[CmdletBinding()]
param(
    [Parameter(ValueFromRemainingArguments)] [string[]] $Files,
    [switch] $Force
)

. (Join-Path $PSScriptRoot 'Database-Common.ps1')

$dbFile = $null
$mediaFile = $null
$isInteractive = -not $Files

if ($isInteractive) {
    $Files = @(Read-FilePath -Prompt 'Path of the database backup (.sql.gz)')
}

foreach ($file in $Files) {
    if (-not $file -or -not (Test-Path -LiteralPath $file)) { throw "File not found: '$file'" }

    $path = (Resolve-Path -LiteralPath $file).Path

    if ($path -like '*.tar.gz') { $mediaFile = $path }
    elseif ($path -like '*.sql.gz' -or $path -like '*.sql') { $dbFile = $path }
    else { throw "Unknown file type: $path" }
}

if (-not $dbFile) { throw 'No database backup (.sql.gz or .sql) given.' }

if ($HasMedia -and -not $mediaFile) {
    # The media archive carries the same timestamp as the database backup
    if ((Split-Path $dbFile -Leaf) -match "^${App}_(\d{8}_\d{6})\.sql(\.gz)?$") {
        $candidate = Join-Path (Split-Path $dbFile -Parent) "${App}-media_$($Matches[1]).tar.gz"

        if (Test-Path -LiteralPath $candidate) {
            $answer = Read-Host "Also restore media from $(Split-Path $candidate -Leaf)? (Y/n)"
            if ($answer -notin @('n', 'no')) { $mediaFile = $candidate }
        }
    }

    if (-not $mediaFile -and $isInteractive) {
        $entered = Read-FilePath -Prompt 'Path of the media archive (.tar.gz), empty to skip'

        if ($entered) {
            if (-not (Test-Path -LiteralPath $entered)) { throw "File not found: '$entered'" }
            $mediaFile = (Resolve-Path -LiteralPath $entered).Path
        }
    }
}

# Resolved before the database is touched, so a missing setting is reported early
$mediaTarget = $null
if ($mediaFile) {
    $mediaTarget = Get-MediaDir
    if (-not $mediaTarget) { throw 'Media folder unknown. Set MEDIA_DIR in database.conf.' }
}

if (-not $Force) {
    Write-Host ''
    Write-Host "Database backup: $(Split-Path $dbFile -Leaf)"
    if ($mediaFile) { Write-Host "Media backup:    $(Split-Path $mediaFile -Leaf) -> $mediaTarget" }
    Write-Host "The LOCAL database '$App' will be replaced."

    if ((Read-Host 'Continue? (y/N)') -notin @('y', 'yes')) {
        Write-Host 'Aborted.'
        return
    }
}

$container = Start-Database
$extension = if ($dbFile -like '*.gz') { '.sql.gz' } else { '.sql' }

Write-Host '=== Restoring database ==='
docker cp (Join-Path $PSScriptRoot 'db-restore.sh') "${container}:/tmp/db-restore.sh"
Assert-ExitCode 'Copying db-restore.sh'
docker cp $dbFile "${container}:/tmp/restore$extension"
Assert-ExitCode 'Copying the dump'
docker exec $container sh /tmp/db-restore.sh "/tmp/restore$extension" $App
Assert-ExitCode 'Restore'
docker exec $container rm -f "/tmp/restore$extension" /tmp/db-restore.sh

if ($mediaFile) {
    Write-Host '=== Restoring media ==='
    $staging = New-TempDir

    try {
        & tar.exe -xzf $mediaFile -C $staging
        Assert-ExitCode 'tar'

        $extracted = Join-Path $staging 'media'
        if (-not (Test-Path $extracted)) { throw "Archive does not contain a top-level 'media' folder." }

        # Copy instead of replacing the folder: a wrong target path never deletes anything
        New-Item -ItemType Directory -Path $mediaTarget -Force | Out-Null
        Copy-Item -Path (Join-Path $extracted '*') -Destination $mediaTarget -Recurse -Force
    }
    finally { Remove-Item -LiteralPath $staging -Recurse -Force }
}

Write-Host '=== Done ==='
