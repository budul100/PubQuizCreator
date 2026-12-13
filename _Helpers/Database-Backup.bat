@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Database-Backup.ps1" %*
if errorlevel 1 echo [ERROR] Backup failed.
pause
