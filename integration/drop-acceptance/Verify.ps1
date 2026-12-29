param([switch]$Full)
$ErrorActionPreference='Stop'
$oldTemp=$env:TEMP
$oldTmp=$env:TMP
Push-Location $PSScriptRoot
try {
$desktop=(Resolve-Path ../../desktop).Path
$compiler=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$files=(Get-ChildItem "$desktop/*.cs" -File).FullName
if ($Full -and (Test-Path -LiteralPath "$desktop/FrameVault.cs") -and !(Test-Path -LiteralPath "$desktop/EnsembleCatalog.cs")) {
    $files+=(Get-Item -LiteralPath ../../avatar/offline-stage/ensemble/EnsembleCatalog.cs).FullName
}
$files+=(Get-ChildItem ../../desktop-orbit/native/OrbitCatalog.cs,../../desktop-orbit/native/OrbitHost.cs,../../desktop-orbit/native/OrbitPicker.cs).FullName
$files+=(Get-Item ./Checks.cs).FullName
$env:TEMP=$env:TMP=$PSScriptRoot
if(!$Full){
    $files=(Get-ChildItem "$desktop/ActorDrop*.cs","$desktop/NativeInvite.cs","./Checks.cs","./Stubs.cs").FullName
    & $compiler /nologo /platform:x64 /codepage:65001 /langversion:5 /target:exe /main:Amadeus.DropChecks /out:Checks.exe /r:System.Drawing.dll /r:System.Windows.Forms.dll $files
}else{
& $compiler /nologo /platform:x64 /codepage:65001 /langversion:5 /target:exe /main:Amadeus.DropChecks /out:Checks.exe /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:Accessibility.dll /r:System.Windows.Forms.dll /r:System.Net.Http.dll "/r:LocalActions=$desktop/bin/Amadeus.Actions.dll" "/r:$desktop/bin/Microsoft.Web.WebView2.Core.dll" "/r:$desktop/bin/Microsoft.Web.WebView2.WinForms.dll" $files
}
if($LASTEXITCODE){throw 'isolated compilation failed'}
& ./Checks.exe
if($LASTEXITCODE){throw 'checks failed'}
} finally {
    $env:TEMP=$oldTemp
    $env:TMP=$oldTmp
    Pop-Location
}
