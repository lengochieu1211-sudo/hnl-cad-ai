@echo off
setlocal
cd /d "%~dp0"
powershell -NoProfile -File "%~dp0scripts\Build-First2023.ps1"
if errorlevel 1 exit /b 1
echo Package produced. AutoCAD runtime verification still required.
