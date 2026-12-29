param([switch]$BuildOnly, [switch]$SamplesOnly)
$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath $PSScriptRoot).FullName
$bin = Join-Path $root '..\..\desktop\bin'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$stage = Join-Path $root ('trial-' + [Guid]::NewGuid().ToString('N'))
if ((Get-Item -LiteralPath $root).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Refusing redirected test directory.' }
$null = New-Item -ItemType Directory -Path $stage
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
try {
    $env:TEMP = $env:TMP = $stage
    foreach ($name in 'WebView2Loader.dll','Microsoft.Web.WebView2.Core.dll') {
        Copy-Item -LiteralPath (Join-Path $bin $name) -Destination $stage
    }
    $exe = Join-Path $stage 'Backdrop.exe'
    & $compiler /nologo /platform:x64 /langversion:5 /codepage:65001 /target:winexe /optimize+ "/out:$exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll "/r:$stage\Microsoft.Web.WebView2.Core.dll" "$root\Backdrop.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    if ($BuildOnly) { Write-Output 'Build OK'; return }
    $options = @{}
    if ($SamplesOnly) { $options.ArgumentList = '--samples' }
    $run = Start-Process -FilePath $exe -WorkingDirectory $stage -WindowStyle Hidden -PassThru -Wait @options
    $log = Join-Path $stage 'check.txt'
    if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Encoding UTF8 }
    if ($run.ExitCode -ne 0) { throw "Backdrop capture failed ($($run.ExitCode))." }
    $outDir = [IO.Path]::GetFullPath((Join-Path $root '..\.work'))
    if (-not (Test-Path -LiteralPath $outDir)) { $null = New-Item -ItemType Directory -Path $outDir }
    if ((Get-Item -LiteralPath $outDir).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Refusing redirected scene directory.' }
    $outputs = 'scene-host.png','scene-light.png','scene-busy.png','check.txt'
    $logName = 'check.txt'
    if ($SamplesOnly) {
        $outputs = 'host-sample.png','light-sample.png','busy-sample.png','check.txt'
        $logName = 'samples.txt'
    }
    foreach ($name in $outputs) {
        $out = if ($name -eq 'check.txt') { Join-Path $root $logName } else { Join-Path $outDir $name }
        if ((Test-Path -LiteralPath $out) -and ((Get-Item -LiteralPath $out).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Refusing redirected test artifact.'
        }
        Copy-Item -LiteralPath (Join-Path $stage $name) -Destination $out -Force
    }
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    $checked = Get-Item -LiteralPath $stage
    if ($checked.Parent.FullName -ne $root -or $checked.Name -notmatch '^trial-[a-f0-9]{32}$' -or
        ($checked.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected cleanup path.' }
    for ($i=0; $i -lt 20; $i++) {
        try { Remove-Item -LiteralPath $checked.FullName -Recurse -Force; break }
        catch { if ($i -ge 19) { throw }; Start-Sleep -Milliseconds 250 }
    }
}

