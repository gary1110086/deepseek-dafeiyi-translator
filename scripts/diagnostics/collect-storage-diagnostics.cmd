@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0collect-storage-diagnostics.ps1"
pause
