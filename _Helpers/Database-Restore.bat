@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Database-Restore.ps1" %*
if errorlevel 1 echo [ERROR] Restore failed.
pause
