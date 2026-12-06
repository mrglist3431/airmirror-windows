@echo off
cd /d "%~dp0"
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Setup-Receiver.ps1"
if errorlevel 1 (
  echo Receiver installation failed. See the message above.
  pause
  exit /b 1
)
pause
