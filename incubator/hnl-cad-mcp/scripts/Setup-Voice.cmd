@echo off
chcp 65001 >nul
echo HNL Voice R52 TEST - download about 240 MB from GitHub and Hugging Face.
echo Read VOICE_PACK.md for licenses, pinned hashes and test limits.
choice /C YN /M "Install local voice files? No speech will be sent to cloud"
if errorlevel 2 exit /b 0
powershell.exe -NoProfile -File "%~dp0Setup-Voice.ps1" -Confirmed
set "HNL_EXIT=%ERRORLEVEL%"
pause
exit /b %HNL_EXIT%
