@echo off
setlocal
set "mode=Console"
if /i "%~1"=="--demo" set "mode=Demo"
if /i "%~1"=="--verify" set "mode=Verify"
if /i "%~1"=="--read" set "mode=Read"
if /i "%~1"=="--build" set "mode=Build"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0run.ps1" -Mode %mode%
set "result=%errorlevel%"
if not "%result%"=="0" if "%mode%"=="Console" pause
exit /b %result%
