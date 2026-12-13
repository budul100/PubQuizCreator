@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Database-Rebuild.ps1" %*
if errorlevel 1 echo [ERROR] Rebuild failed.
pause
