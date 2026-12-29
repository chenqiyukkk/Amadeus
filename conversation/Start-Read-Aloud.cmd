@echo off
setlocal
cd /d "%~dp0"
set "OPENAI_API_KEY="
set "PYTHONPATH="
set "reader_mode=--open"
if /i "%~1"=="--serve" set "reader_mode="
python.exe -B -X utf8 -u "%~dp0read_aloud.py" --preload --idle-exit 1800 %reader_mode%
if errorlevel 1 (
  echo Amadeus reader failed. Check Python, aiohttp and port 18766.
  if defined reader_mode pause
  exit /b 1
)
