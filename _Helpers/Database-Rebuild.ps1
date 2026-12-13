# LOCAL: deletes the dev database volume and creates an empty database from the migrations.
# Migrations are never deleted: the server databases already depend on them.
[CmdletBinding()]
param([switch] $Force)

. (Join-Path $PSScriptRoot 'Database-Common.ps1')

if (-not $Force) {
    Write-Host "All data of the LOCAL database '$App' will be deleted."

    if ((Read-Host 'Continue? (y/N)') -notin @('y', 'yes')) {
        Write-Host 'Aborted.'
        return
    }
}

docker compose -f $ComposeFile down -v
Assert-ExitCode 'docker compose down'
docker compose -f $ComposeFile up -d
Assert-ExitCode 'docker compose up'
Start-Database | Out-Null

$address = docker compose -f $ComposeFile port db 5432
Assert-ExitCode 'Reading the database port'
$port = ($address -split ':')[-1]

$previous = $env:ConnectionStrings__Default
$env:ConnectionStrings__Default = "Host=localhost;Port=$port;Database=$App;Username=$App;Password=dev"

try {
    Write-Host '=== Applying migrations ==='
    dotnet ef database update --project (Join-Path $Root "$Name.Data") --startup-project (Join-Path $Root "$Name.Web")
    Assert-ExitCode 'dotnet ef database update'
}
finally { $env:ConnectionStrings__Default = $previous }

Write-Host '=== Done ==='
