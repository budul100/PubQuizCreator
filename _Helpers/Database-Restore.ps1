<#
.SYNOPSIS
    Restores a downloaded server backup into the local development database of
    docker-compose.dev.yml. Optionally restores the matching media archive.

.DESCRIPTION
    - Takes the backup files as arguments (drag and drop onto Database-Restore.bat)
      or asks for their paths
    - Checks dump integrity and required extensions BEFORE touching the local database
    - Drops and recreates the local database
    - Ignores the owners and grants of the dump, everything belongs to the local user
    - Copies the media files into the local media folder, existing files stay

.PARAMETER Files
    Database backup (.sql.gz or .sql) and optionally the media archive (.tar.gz), in any order.

.PARAMETER SkipMedia
    Do not restore media.

.PARAMETER Force
    Skip the confirmation prompt.

.EXAMPLE
    .\Database-Restore.bat

.EXAMPLE
    .\Database-Restore.bat D:\Temp\pubquizcreator_20261213_030000.sql.gz D:\Temp\pubquizcreator-media_20261213_030000.tar.gz
#>
[CmdletBinding()]
param(
    [Parameter(ValueFromRemainingArguments)] [string[]] $Files,
    [switch] $SkipMedia,
    [switch] $Force
)

# ---------------------------------------------------------------------------
# Configuration
# ---------------------------------------------------------------------------

# Must match the file prefix used by the server backup script
$AppName = 'pubquizcreator'

# Local database of docker-compose.dev.yml, the user is the superuser there
$DbName     = 'pubquizcreator'
$DbUser     = 'pubquizcreator'
$DbPassword = 'dev'
$DbHost     = 'localhost'
$DbPort     = 5433

# Media folder of the local app. Empty: read Media:StoragePath from the user secrets of the web project
$MediaDir = ''

$WebProject = Join-Path (Split-Path $PSScriptRoot -Parent) 'PubQuizCreator.Web'

# Optional explicit path to psql.exe; otherwise PATH and Program Files are searched
$PsqlPath = $null

# ---------------------------------------------------------------------------
# Implementation
# ---------------------------------------------------------------------------

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Resolve-Psql {
    if ($PsqlPath) {
        if (-not (Test-Path $PsqlPath)) { throw "psql not found at '$PsqlPath'." }
        return $PsqlPath
    }

    $cmd = Get-Command psql -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    # Pick the highest installed major version
    $candidate = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\psql.exe' -ErrorAction SilentlyContinue |
        Sort-Object { [int]($_.Directory.Parent.Name -replace '\D', '') } -Descending |
        Select-Object -First 1

    if (-not $candidate) { throw 'psql.exe not found. Set $PsqlPath in the configuration block.' }
    return $candidate.FullName
}

function Invoke-Psql {
    param(
        [Parameter(Mandatory)] [string] $Database,
        [Parameter(Mandatory)] [string[]] $Arguments
    )

    # -X: ignore psqlrc, -q: suppress command tags, ON_ERROR_STOP: abort on first error
    & $script:Psql -X -q -h $DbHost -p $DbPort -U $DbUser -d $Database -v ON_ERROR_STOP=1 @Arguments
    if ($LASTEXITCODE -ne 0) { throw "psql failed with exit code $LASTEXITCODE." }
}

function Expand-GzipFile {
    param(
        [Parameter(Mandatory)] [string] $Source,
        [Parameter(Mandatory)] [string] $Destination
    )

    $inStream = [System.IO.File]::OpenRead($Source)
    try {
        $gzip = New-Object System.IO.Compression.GZipStream($inStream, [System.IO.Compression.CompressionMode]::Decompress)
        try {
            $outStream = [System.IO.File]::Create($Destination)
            try { $gzip.CopyTo($outStream) } finally { $outStream.Dispose() }
        }
        finally { $gzip.Dispose() }
    }
    finally { $inStream.Dispose() }
}

function Remove-Ownership {
    param(
        [Parameter(Mandatory)] [string] $Source,
        [Parameter(Mandatory)] [string] $Destination
    )

    # Server roles do not have to exist locally
    $pattern = [regex] '^(ALTER .+ OWNER TO [^;]+;|GRANT .+ TO [^;]+;|REVOKE .+ FROM [^;]+;|ALTER DEFAULT PRIVILEGES .+;)$'
    $encoding = New-Object System.Text.UTF8Encoding($false)

    $reader = New-Object System.IO.StreamReader($Source, $encoding)
    try {
        $writer = New-Object System.IO.StreamWriter($Destination, $false, $encoding)
        try {
            $writer.NewLine = "`n"

            while ($null -ne ($line = $reader.ReadLine())) {
                if (-not $pattern.IsMatch($line)) { $writer.WriteLine($line) }
            }
        }
        finally { $writer.Dispose() }
    }
    finally { $reader.Dispose() }
}

function Get-RequiredExtensions {
    param([Parameter(Mandatory)] [string] $SqlFile)

    Select-String -Path $SqlFile -Pattern '^CREATE EXTENSION IF NOT EXISTS "?(\w+)"?' |
        ForEach-Object { $_.Matches[0].Groups[1].Value } |
        Sort-Object -Unique
}

function Read-FilePath {
    param([Parameter(Mandatory)] [string] $Prompt)

    # Explorer copies paths with surrounding quotes
    return (Read-Host $Prompt).Trim().Trim('"')
}

function Get-MediaDir {
    if ($MediaDir) { return $MediaDir }

    $line = dotnet user-secrets list --project $WebProject |
        Where-Object { $_ -like 'Media:StoragePath = *' } |
        Select-Object -First 1

    if (-not $line) { return $null }

    $path = ($line -split ' = ', 2)[1]

    # A relative path starts at the web project, the content root of the app
    if (-not [System.IO.Path]::IsPathRooted($path)) { $path = Join-Path $WebProject $path }

    return $path
}

function Restore-Media {
    param(
        [Parameter(Mandatory)] [string] $Archive,
        [Parameter(Mandatory)] [string] $TargetDir
    )

    $tempDir = Join-Path ([System.IO.Path]::GetTempPath()) ("{0}_media_{1}" -f $AppName, [guid]::NewGuid())
    New-Item -ItemType Directory -Path $tempDir | Out-Null

    try {
        & tar.exe -xzf $Archive -C $tempDir
        if ($LASTEXITCODE -ne 0) { throw "tar failed with exit code $LASTEXITCODE." }

        $extracted = Join-Path $tempDir 'media'
        if (-not (Test-Path $extracted)) { throw "Archive does not contain a top-level 'media' folder." }

        # Copy instead of replacing the folder: a wrong target path never deletes anything
        New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
        Copy-Item -Path (Join-Path $extracted '*') -Destination $TargetDir -Recurse -Force
    }
    finally {
        if (Test-Path $tempDir) { Remove-Item $tempDir -Recurse -Force }
    }
}

# --- Resolve input files ----------------------------------------------------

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

# The media archive carries the same timestamp as the database backup
if (-not $mediaFile -and -not $SkipMedia -and (Split-Path $dbFile -Leaf) -match "^${AppName}_(\d{8}_\d{6})\.sql(\.gz)?$") {
    $candidate = Join-Path (Split-Path $dbFile -Parent) ("{0}-media_{1}.tar.gz" -f $AppName, $Matches[1])

    if (Test-Path -LiteralPath $candidate) {
        $answer = Read-Host "Also restore media from $(Split-Path $candidate -Leaf)? (Y/n)"
        if ($answer -notin @('n', 'N', 'no')) { $mediaFile = $candidate }
    }
}

if (-not $mediaFile -and -not $SkipMedia -and $isInteractive) {
    $entered = Read-FilePath -Prompt 'Path of the media archive (.tar.gz), empty to skip'

    if ($entered) {
        if (-not (Test-Path -LiteralPath $entered)) { throw "File not found: '$entered'" }
        $mediaFile = (Resolve-Path -LiteralPath $entered).Path
    }
}

if ($SkipMedia) { $mediaFile = $null }

# Resolved before the database is touched, so a missing setting is reported early
$mediaTarget = $null
if ($mediaFile) {
    $mediaTarget = Get-MediaDir

    if (-not $mediaTarget) {
        throw "Media folder unknown. Set `$MediaDir in the script or the user secret 'Media:StoragePath'."
    }
}

$script:Psql = Resolve-Psql
$previousPgPassword = $env:PGPASSWORD
$tempSqlFile = $null
$filteredSqlFile = $null

try {
    Write-Host ''
    Write-Host "Using $(& $script:Psql --version)"

    $env:PGPASSWORD = $DbPassword

    # --- Prepare and validate dump (nothing is changed locally yet) ---------

    if ($dbFile -like '*.gz') {
        Write-Host '=== Decompressing dump ==='
        $tempSqlFile = Join-Path ([System.IO.Path]::GetTempPath()) ("{0}_{1}.sql" -f $AppName, [guid]::NewGuid())
        Expand-GzipFile -Source $dbFile -Destination $tempSqlFile
        $sqlFile = $tempSqlFile
    }
    else {
        $sqlFile = $dbFile
    }

    $tail = Get-Content -Path $sqlFile -Tail 10
    if (-not ($tail -match 'PostgreSQL database dump complete')) {
        throw 'Dump file looks incomplete (end marker missing).'
    }

    Write-Host '=== Checking required extensions ==='
    foreach ($extension in @(Get-RequiredExtensions -SqlFile $sqlFile)) {
        $available = Invoke-Psql -Database 'postgres' -Arguments @(
            '-t', '-A', '-c', "SELECT count(*) FROM pg_available_extensions WHERE name = '$extension';")
        if ([int]$available -eq 0) {
            throw "Extension '$extension' is required by the dump but not installed on the local PostgreSQL server."
        }
        Write-Host "    ${extension}: available"
    }

    # --- Confirm ----------------------------------------------------------------

    if (-not $Force) {
        Write-Host ''
        Write-Host "DB backup:    $(Split-Path $dbFile -Leaf)"
        if ($mediaFile) { Write-Host "Media backup: $(Split-Path $mediaFile -Leaf)" }
        Write-Host ''
        Write-Host "WARNING: Database '$DbName' on ${DbHost}:$DbPort will be DROPPED and recreated."
        if ($mediaFile) { Write-Host "         Media files are copied to '$mediaTarget'." }

        $answer = Read-Host 'Continue? (y/N)'
        if ($answer -notin @('y', 'Y', 'yes')) {
            Write-Host 'Aborted.'
            return
        }
    }

    # --- Restore database -------------------------------------------------------

    $filteredSqlFile = Join-Path ([System.IO.Path]::GetTempPath()) ("{0}_{1}.sql" -f $AppName, [guid]::NewGuid())
    Remove-Ownership -Source $sqlFile -Destination $filteredSqlFile

    Write-Host "=== Dropping database '$DbName' (if exists) ==="
    Invoke-Psql -Database 'postgres' -Arguments @('-c', "DROP DATABASE IF EXISTS $DbName WITH (FORCE);")

    Write-Host "=== Creating database '$DbName' ==="
    Invoke-Psql -Database 'postgres' -Arguments @('-c', "CREATE DATABASE $DbName;")

    Write-Host '=== Restoring dump ==='
    Invoke-Psql -Database $DbName -Arguments @('-f', $filteredSqlFile)

    $tableCount = Invoke-Psql -Database $DbName -Arguments @(
        '-t', '-A', '-c', "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public';")
    Write-Host "    $tableCount tables in public schema"

    # --- Restore media ------------------------------------------------------------

    if ($mediaFile) {
        Write-Host '=== Restoring media ==='
        Restore-Media -Archive $mediaFile -TargetDir $mediaTarget
    }

    Write-Host ''
    Write-Host "=== Done: $(Split-Path $dbFile -Leaf) ==="
    Write-Host "Connection string: Host=$DbHost;Port=$DbPort;Database=$DbName;Username=$DbUser;Password=$DbPassword"
}
finally {
    foreach ($temp in @($tempSqlFile, $filteredSqlFile)) {
        if ($temp -and (Test-Path $temp)) { Remove-Item $temp -Force }
    }
    $env:PGPASSWORD = $previousPgPassword
}
