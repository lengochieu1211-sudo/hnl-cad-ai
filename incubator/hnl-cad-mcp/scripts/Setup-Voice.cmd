@echo off
chcp 65001 >nul
echo HNL Voice - download once, use offline.
echo See VOICE_PACK.md. No speech is sent to the cloud.
choice /C YN /M "Install or verify local voice files?"
if errorlevel 2 exit /b 0
"%~dp0..\HNL-CAD-MCP.exe" --setup-voice
set "HNL_EXIT=%ERRORLEVEL%"
pause
exit /b %HNL_EXIT%
