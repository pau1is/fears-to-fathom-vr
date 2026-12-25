@echo off
title Fears to Fathom VR - Ironbark Lookout
if not exist "%~dp0installer\install.ps1" (
  echo Please unpack the whole zip archive first, then start Uninstall.cmd again.
  pause
  exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\install.ps1" -Uninstall %*
set "CODE=%ERRORLEVEL%"
echo.
pause
exit /b %CODE%
