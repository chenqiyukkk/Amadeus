# This script only builds the launcher and its artwork. It never builds or starts the wallpaper.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop') {
    $windowsPowerShell = [IO.Path]::Combine([Environment]::SystemDirectory, 'WindowsPowerShell\v1.0\powershell.exe')
    & $windowsPowerShell -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $PSCommandPath
    if ($LASTEXITCODE -ne 0) { throw 'Launcher build failed in Windows PowerShell.' }
    return
}
$compiler = [IO.Path]::Combine([Environment]::GetFolderPath('Windows'), 'Microsoft.NET\Framework64\v4.0.30319\csc.exe')
if (-not [IO.File]::Exists($compiler)) { throw 'Requires Windows x64 and .NET Framework 4.8.' }
$icon = Join-Path $PSScriptRoot 'Amadeus.ico'
$destination = Join-Path $PSScriptRoot 'Amadeus.exe'
foreach ($target in @($PSScriptRoot, $icon, $destination)) {
    if ((Test-Path -LiteralPath $target) -and ([IO.File]::GetAttributes($target) -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Refusing a redirected launcher output.'
    }
}
$stage = Join-Path $PSScriptRoot ('build-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($stage) | Out-Null
$stagedExe = Join-Path $stage 'Amadeus.exe'
$stagedIcon = Join-Path $stage 'Amadeus.ico'
try {
    $art = Join-Path $PSScriptRoot 'Emblem.cs'
    if (-not ('Amadeus.Design.Emblem' -as [type])) {
        Add-Type -TypeDefinition ([IO.File]::ReadAllText($art)) -ReferencedAssemblies 'System.dll','System.Drawing.dll'
    }
    [Amadeus.Design.Emblem]::Save($stagedIcon)
    $manifest = Join-Path $PSScriptRoot 'app.manifest'
    $sources = 'Launcher.cs','Checks.cs','UpdateCard.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
    $options = @('/nologo','/platform:x64','/langversion:5','/target:winexe','/optimize+','/codepage:65001',
                 '/r:System.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll',
                 "/win32icon:$stagedIcon","/win32manifest:$manifest","/out:$stagedExe")
    & $compiler @options $sources
    if ($LASTEXITCODE -ne 0 -or -not [IO.File]::Exists($stagedExe)) { throw 'Launcher compilation failed.' }
    foreach ($pair in @(@($stagedExe, $destination), @($stagedIcon, $icon))) {
        if ([IO.File]::Exists($pair[1])) { [IO.File]::Replace($pair[0], $pair[1], $pair[0] + '.old') }
        else { [IO.File]::Move($pair[0], $pair[1]) }
    }
    Write-Output 'Built desktop\launcher\Amadeus.exe and desktop\launcher\Amadeus.ico.'
} finally {
    foreach ($file in @($stagedExe, $stagedIcon, ($stagedExe + '.old'), ($stagedIcon + '.old'))) {
        if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($stage)
}
