# Compiles isolated fixtures into a fresh temp directory. -Installed reads names
# from the local shell catalog but reports only counts and known lookup results.
param([switch] $Installed)
$ErrorActionPreference='Stop'
$root=[IO.Directory]::GetParent($PSScriptRoot).FullName
$test=New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('amadeus-launch-index-'+[guid]::NewGuid().ToString('N')))
$exe=Join-Path $test.FullName 'LauncherChecks.exe'
$sources=@('desktop\DockIndex.cs','desktop\DockCatalog.cs','desktop\DockTasks.cs','desktop\DockShellItems.cs','desktop\DockArt.cs','desktop\DockLauncher.cs','desktop-orbit\native\OrbitCatalog.cs','desktop-orbit\native\OrbitHost.cs','integration\LauncherChecks.cs') | ForEach-Object {Join-Path $root $_}
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /out:$exe $sources
if($LASTEXITCODE -ne 0){throw 'Failed to compile launcher checks.'}
if($Installed){& $exe --installed}else{& $exe}
if($LASTEXITCODE -ne 0){throw 'Launcher checks failed.'}

