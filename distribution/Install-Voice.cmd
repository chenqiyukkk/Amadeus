@echo off
setlocal
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-Voice.ps1"
if errorlevel 1 (
  echo Voice installation failed. See the error above.
  pause
  exit /b 1
)
exit /b 0
