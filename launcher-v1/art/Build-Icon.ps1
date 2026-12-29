param()
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'Missing .NET Framework x64 compiler.' }
$source = Join-Path $PSScriptRoot 'AmadeusIcon.cs'
$icon = Join-Path $PSScriptRoot 'Amadeus.ico'
foreach ($path in $PSScriptRoot,$source,$icon,(Join-Path $PSScriptRoot 'Preview.png')) {
    if ((Test-Path -LiteralPath $path) -and
        ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Refusing redirected artwork path.'
    }
}
$work = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot ('icon build ' + [Guid]::NewGuid().ToString('N')))).FullName
$maker = Join-Path $work 'Maker.exe'
$probe = Join-Path $work 'Probe.exe'
$originalTemp = $env:TEMP
$originalTmp = $env:TMP
try {
    $env:TEMP = $env:TMP = $work
    $common = @('/nologo', '/platform:x64', '/optimize+', '/langversion:5', '/codepage:65001', '/r:System.Drawing.dll')
    & $compiler @common /target:exe "/out:$maker" $source
    if ($LASTEXITCODE -ne 0) { throw 'Could not compile the icon generator.' }
    & $maker $PSScriptRoot
    if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed.' }
    & $compiler @common /target:winexe /define:PROBE "/win32icon:$icon" "/out:$probe" $source
    if ($LASTEXITCODE -ne 0) { throw 'Failed to embed icon into sample Windows executable.' }
    $result = Start-Process -FilePath $probe -WorkingDirectory $PSScriptRoot -PassThru -WindowStyle Hidden -Wait
    if ($result.ExitCode -ne 0) { throw "Icon extraction check failed ($($result.ExitCode))." }
    Write-Output 'PASS /win32icon (x64 winexe), System.Drawing.Icon (16-128), native extraction (16-256)'
} finally {
    $env:TEMP = $originalTemp
    $env:TMP = $originalTmp
    if ((Get-Item -LiteralPath $work).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected build path.' }
    foreach ($path in $maker, $probe) {
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path -Force }
    }
    [IO.Directory]::Delete($work)
}
