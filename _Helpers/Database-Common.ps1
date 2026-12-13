# Shared settings and functions of the local database scripts

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$config = @{}
foreach ($line in Get-Content (Join-Path $PSScriptRoot 'database.conf')) {
    if ($line -match '^\s*(\w+)\s*=\s*(.*?)\s*$') { $config[$Matches[1]] = $Matches[2] }
}

$Name        = $config['NAME']
$App         = $Name.ToLowerInvariant()
$HasMedia    = $config['MEDIA'] -eq 'true'
$Root        = Split-Path $PSScriptRoot -Parent
$ComposeFile = Join-Path $Root 'docker-compose.dev.yml'

function Assert-ExitCode {
    param([Parameter(Mandatory)] [string] $Step)

    if ($LASTEXITCODE -ne 0) { throw "$Step failed with exit code $LASTEXITCODE." }
}

# Starts the dev database and returns the container id
function Start-Database {
    docker compose -f $ComposeFile up -d db | Out-Host
    Assert-ExitCode 'Starting the database (is Docker Desktop running?)'

    # -h localhost checks TCP: during initialization Postgres only listens on the socket
    for ($i = 0; $i -lt 30; $i++) {
        docker compose -f $ComposeFile exec -T db pg_isready -h localhost -U $App | Out-Null

        if ($LASTEXITCODE -eq 0) {
            $id = docker compose -f $ComposeFile ps -q db
            Assert-ExitCode 'Reading the container id'
            return $id
        }

        Start-Sleep -Seconds 2
    }

    throw 'PostgreSQL did not become ready within 60 seconds.'
}

function Read-FilePath {
    param([Parameter(Mandatory)] [string] $Prompt)

    # Explorer copies paths with surrounding quotes
    return (Read-Host $Prompt).Trim().Trim('"')
}

# MEDIA_DIR from database.conf, otherwise the user secret Media:StoragePath of the web project
function Get-MediaDir {
    if ($config['MEDIA_DIR']) { return $config['MEDIA_DIR'] }

    $webProject = Join-Path $Root "$Name.Web"
    $line = dotnet user-secrets list --project $webProject |
        Where-Object { $_ -like 'Media:StoragePath = *' } |
        Select-Object -First 1

    if (-not $line) { return $null }

    $path = ($line -split ' = ', 2)[1]

    # A relative path starts at the web project, the content root of the app
    if (-not [System.IO.Path]::IsPathRooted($path)) { $path = Join-Path $webProject $path }

    return $path
}

function New-TempDir {
    $path = Join-Path ([System.IO.Path]::GetTempPath()) ("{0}_{1}" -f $App, [guid]::NewGuid())
    New-Item -ItemType Directory -Path $path | Out-Null
    return $path
}
