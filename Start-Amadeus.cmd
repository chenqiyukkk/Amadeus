@echo off
setlocal
pushd "%~dp0"
if /i "%~1"=="--verify-experience" goto verifyexperience
if exist "desktop\bin\Amadeus.Desktop.exe" if not exist "desktop\.cache\native-rebuild" goto dispatch
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0desktop\build.ps1" -OnLaunch
if "%errorlevel%"=="3" goto busy
if errorlevel 1 goto error
:dispatch
if /i "%~1"=="--verify-wallpaper" goto verifywall
if /i "%~1"=="--verify-motion" goto verifymotion
if /i "%~1"=="--verify-pause" goto verifypause
if /i "%~1"=="--verify-actions" goto verifyactions
if /i "%~1"=="--verify" goto verify
if /i "%~1"=="--verify-native" goto verifynative
if /i "%~1"=="--debug" (
  start "" "desktop\bin\Amadeus.Desktop.exe" --local
) else if /i "%~1"=="--preview" (
  start "" "desktop\bin\Amadeus.Desktop.exe" --local --scene
) else if "%~1"=="" (
  start "" "desktop\bin\Amadeus.Desktop.exe" --local --desktop
) else (
  echo Unknown Amadeus option.
  popd
  exit /b 2
)
if errorlevel 1 goto error
popd
exit /b 0
:verifynative
start "" /wait "desktop\bin\Amadeus.Desktop.exe" --local --desktop --verify-native
if "%errorlevel%"=="3" goto busy
goto result
:verifyexperience
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0desktop\build.ps1" -CheckExperience
goto result
:verifypause
if /i "%~2"=="--baseline" (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0integration\verify.ps1" -PauseCheck -Baseline
) else (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0integration\verify.ps1" -PauseCheck
)
goto result
:verifymotion
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0integration\verify.ps1" -Motion
goto result
:verifywall
if /i "%~2"=="--record" (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0integration\verify.ps1" -Wallpaper -Record
) else (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0integration\verify.ps1" -Wallpaper
)
goto result
:verifyactions
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0integration\verify.ps1" -Actions -Record
goto result
:verify
if /i "%~2"=="--record" (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0integration\verify.ps1" -Record
) else (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0integration\verify.ps1"
)
:result
set "result=%errorlevel%"
popd
exit /b %result%
:busy
echo Amadeus is already running. Exit Amadeus from the tray, then start again.
if "%~1"=="" pause
popd
exit /b 3
:error
echo Amadeus could not start. See README.md.
if exist "desktop\.cache\native-rebuild" echo Update pending. Exit Amadeus from the tray, then start again.
if /i "%~1"=="--verify-native" (
  popd
  exit /b 1
)
if /i not "%~1"=="--verify" if /i not "%~1"=="--verify-actions" if /i not "%~1"=="--verify-wallpaper" if /i not "%~1"=="--verify-motion" if /i not "%~1"=="--verify-pause" pause
popd
exit /b 1
