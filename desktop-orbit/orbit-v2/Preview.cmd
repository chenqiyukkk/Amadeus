@echo off
setlocal
set "mode=preview"
if /i "%~1"=="--verify" set "mode=verify"
if /i "%~1"=="--record" set "mode=record"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" -Mode "%mode%"
exit /b %errorlevel%
