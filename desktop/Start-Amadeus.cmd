@echo off
setlocal
pushd "%~dp0"
if exist "bin\Amadeus.Desktop.exe" goto launch
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
if errorlevel 1 (
  echo Build failed. See desktop\README.md.
  popd
  exit /b 1
)
:launch
if /i "%~1"=="--verify" (
  start "" /wait "bin\Amadeus.Desktop.exe" %*
) else (
  start "" "bin\Amadeus.Desktop.exe" %*
)
set "status=%errorlevel%"
popd
exit /b %status%
