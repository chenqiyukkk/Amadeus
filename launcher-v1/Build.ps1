#requires -Version 5.1
# Only writes in launcher-v1. The host and its SDK are never built or run here.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = [IO.Directory]::GetParent($PSScriptRoot).FullName
$csc = [IO.Path]::Combine([Environment]::GetFolderPath('Windows'), 'Microsoft.NET\Framework64\v4.0.30319\csc.exe')
$destination = $PSScriptRoot
$target = [IO.Path]::Combine($destination, 'Amadeus.exe')
$work = [IO.Path]::Combine($PSScriptRoot, 'build-' + [Guid]::NewGuid().ToString('N'))
$exe = [IO.Path]::Combine($work, 'Amadeus.exe')
$manifest = [IO.Path]::Combine($work, 'Release.txt')
$icon = [IO.Path]::Combine($PSScriptRoot, 'art\Amadeus.ico')
$app = [IO.Path]::Combine($PSScriptRoot, 'src\app.manifest')
$sources = 'Launcher.cs','Checks.cs','Update.cs','Dialogs.cs' | ForEach-Object {
    [IO.Path]::Combine($PSScriptRoot, 'src', $_)
}
function Assert-LocalBuildInput([string]$Path) {
    while ($Path) {
        if ([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::ReparsePoint) {
            throw "Redirected build input refused: $Path"
        }
        $Path = [IO.Path]::GetDirectoryName($Path)
    }
}
foreach ($item in (@($PSScriptRoot, $icon, $app) + $sources)) { Assert-LocalBuildInput $item }
[IO.Directory]::CreateDirectory($destination) | Out-Null
Assert-LocalBuildInput $destination
if ([IO.File]::Exists($target)) { Assert-LocalBuildInput $target }
# Pin the installed release and the exact list of source names. Update code never
# accepts a script, filename, executable or arguments from a marker or a caller.
$release = foreach ($name in 'Amadeus.Desktop.exe', 'Amadeus.Actions.dll') {
    $path = [IO.Path]::Combine($root, 'desktop\bin', $name)
    if ([IO.File]::Exists($path)) {
        Assert-LocalBuildInput $path
        if ([Reflection.AssemblyName]::GetAssemblyName($path).Name -cne [IO.Path]::GetFileNameWithoutExtension($name)) { throw "Unexpected assembly: $name" }
        (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    } else { 'absent' }
}
Assert-LocalBuildInput ([IO.Path]::Combine($root,'desktop'))
$names = Get-ChildItem -LiteralPath ([IO.Path]::Combine($root,'desktop')) -File -Filter '*.cs' | Sort-Object Name | ForEach-Object {
    if ($_.Name -cnotmatch '^[A-Za-z][A-Za-z0-9_.]*\.cs$') { throw 'Unexpected C# filename.' }
    Assert-LocalBuildInput $_.FullName
    $_.Name
}
if ($names -cnotcontains 'Program.cs') { throw 'Missing desktop sources.' }
[IO.Directory]::CreateDirectory($work) | Out-Null
try {
    [IO.File]::WriteAllLines($manifest, [string[]]($release + $names), [Text.Encoding]::ASCII)
    $flags = @('/nologo','/platform:x64','/target:winexe','/langversion:5','/codepage:65001',
        '/optimize+','/warnaserror+','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
        '/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll',
        "/win32icon:$icon","/win32manifest:$app","/resource:$manifest,Release.txt","/out:$exe")
    & $csc @flags $sources
    if ($LASTEXITCODE -ne 0 -or -not [IO.File]::Exists($exe)) { throw 'Launcher compilation failed.' }
    if ([IO.File]::Exists($target)) { [IO.File]::Replace($exe,$target,[System.Management.Automation.Language.NullString]::Value) }
    else { [IO.File]::Move($exe,$target) }
    Get-FileHash -LiteralPath $target -Algorithm SHA256
} finally {
    foreach ($file in $exe, $manifest) { if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) } }
    [IO.Directory]::Delete($work)
}
