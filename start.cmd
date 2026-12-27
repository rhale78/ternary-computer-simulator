@echo off
pwsh -NoProfile -ExecutionPolicy Bypass -File "%~dp0start.ps1" %*
if errorlevel 9009 powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0start.ps1" %*
if errorlevel 1 pause
