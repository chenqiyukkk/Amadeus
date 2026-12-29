param([Parameter(Mandatory=$true)][string]$Project,
      [Parameter(Mandatory=$true)][string]$OutputFolder,
      [switch]$MeasureOnly)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Project).Path
$folder=[IO.Path]::GetFullPath($OutputFolder)
if(Test-Path -LiteralPath $folder){throw 'Use a new test directory.'}
[void][IO.Directory]::CreateDirectory($folder)
$exe=Join-Path $folder 'LineClock.exe'
$fixture=Join-Path $PSScriptRoot 'LineClock.cs'
$source=Join-Path $root 'desktop\JapaneseSource.cs'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /target:exe /codepage:65001 /platform:x64 /r:System.Web.Extensions.dll ('/out:'+$exe) $fixture $source
if($LASTEXITCODE -ne 0){exit 1}
if($MeasureOnly){ & $exe $root $folder --timing }else{ & $exe $root $folder }
exit $LASTEXITCODE
