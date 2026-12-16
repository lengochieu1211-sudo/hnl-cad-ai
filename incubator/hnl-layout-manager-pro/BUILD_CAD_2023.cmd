@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (
  echo Install Microsoft .NET 10 SDK x64 first: https://dotnet.microsoft.com/download/dotnet/10.0
  pause
  exit /b 1
)
powershell.exe -NoProfile -File "%~dp0scripts\Build-Installed.ps1" -Year 2023
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" echo BUILD FAILED. See output above. No DLL was installed.
if "%RC%"=="0" echo Build completed. Test NETLOAD and LTO on a copy of a DWG before installation.
pause
exit /b %RC%
