@echo off
setlocal
set "mode=preview"
if /i "%~1"=="--verify" set "mode=verify"
if /i "%~1"=="--record" set "mode=record"
if /i "%~1"=="--compare" set "mode=compare"
if /i "%~1"=="--posters" set "mode=posters"
if /i "%~1"=="--host" set "mode=host"
if not "%~1"=="" if "%mode%"=="preview" exit /b 2
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" -Mode "%mode%"
exit /b %errorlevel%
