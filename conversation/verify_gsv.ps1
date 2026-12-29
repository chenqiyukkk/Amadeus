param([switch]$Model,[switch]$IdleCheck)
$ErrorActionPreference='Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $folder=Join-Path $PSScriptRoot 'voice_data'
    $out=Join-Path $folder ('verify-gsv-'+[Guid]::NewGuid().ToString('N')+'.exe')
    & $compiler /nologo /langversion:5 /platform:x64 /codepage:65001 /r:System.Web.Extensions.dll "/out:$out" conversation\GsvCheck.cs desktop\JapaneseSource.cs desktop\LocalJapaneseAudio.cs desktop\GsvSequence.cs desktop\GsvPipe.cs
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }
    if ($IdleCheck) { & $out --model --idle --installed } elseif ($Model) { & $out --model --installed } else { & $out --installed }
    if ($LASTEXITCODE -ne 0) { throw 'Voice check failed' }
} finally {
    if ($out -and (Test-Path -LiteralPath $out -PathType Leaf)) { Remove-Item -LiteralPath $out -Force }
    Pop-Location
}
