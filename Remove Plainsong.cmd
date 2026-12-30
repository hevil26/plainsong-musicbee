@echo off
rem Double-click this file to remove Plainsong. Close MusicBee first.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" -Uninstall
echo.
pause
