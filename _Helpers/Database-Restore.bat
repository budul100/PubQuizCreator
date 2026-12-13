@echo off
setlocal

REM Restores a downloaded server backup into the local development database (docker-compose.dev.yml).
REM Drag the .sql.gz (and the media .tar.gz) onto this file, or double click and enter the paths.

set COMPOSE_FILE=%~dp0..\docker-compose.dev.yml

echo [INFO] Starting the database container...
docker compose -f "%COMPOSE_FILE%" up -d db
if errorlevel 1 (
    echo [ERROR] Could not start the database. Is Docker Desktop running?
    pause
    exit /b 1
)

REM PostgreSQL may still be initializing after the container has started
set /a elapsed=0
:wait_db
docker compose -f "%COMPOSE_FILE%" exec -T db pg_isready -h localhost -U pubquizcreator >nul 2>&1
if not errorlevel 1 goto db_ready
if %elapsed% geq 60 (
    echo [ERROR] PostgreSQL did not become ready within 60 seconds.
    pause
    exit /b 1
)
timeout /t 2 /nobreak >nul
set /a elapsed+=2
goto wait_db

:db_ready
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Database-Restore.ps1" %*
if errorlevel 1 echo [ERROR] Restore failed.

pause
