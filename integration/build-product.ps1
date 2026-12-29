#requires -Version 5.1
# Build the launcher from the current source tree without writing launcher-v1,
# changing desktop/bin, touching native-rebuild, or starting either executable.
# -Install publishes only the launcher. For a changed host, separately run
# desktop/build.ps1 -PrepareUpdate before the next cold launch.
[CmdletBinding()]
param([switch]$Install, [switch]$Portable)
if ($Install -and $Portable) { throw 'Do not install a portable launcher in a source tree.' }
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = [IO.Directory]::GetParent($PSScriptRoot).FullName
$desktop = [IO.Path]::Combine($root, 'desktop')
$launcher = [IO.Path]::Combine($root, 'launcher-v1')
$icon = [IO.Path]::Combine($launcher, 'art\Amadeus.ico')
$app = [IO.Path]::Combine($launcher, 'src\app.manifest')
$sync = [IO.Path]::Combine($PSScriptRoot, 'sync-orbit.py')
$adapter = [IO.Path]::Combine($PSScriptRoot, 'launcher-next\Sync-Launcher.ps1')
$csc = [IO.Path]::Combine([Environment]::GetFolderPath('Windows'), 'Microsoft.NET\Framework64\v4.0.30319\csc.exe')
$output = [IO.Path]::Combine($PSScriptRoot, 'test-output\launcher-build')
$target = [IO.Path]::Combine($output, 'Amadeus.exe')
$sources = 'Launcher.cs','Checks.cs','Update.cs','Dialogs.cs' | ForEach-Object {
    [IO.Path]::Combine($launcher, 'src', $_)
}
$sources += [IO.Path]::Combine($PSScriptRoot, 'ProductEntry.cs')
$sources += [IO.Path]::Combine($desktop, 'EnsembleCatalog.cs')
$sources += [IO.Path]::Combine($desktop, 'FrameVault.cs')

function Assert-ProductPath([string]$Path) {
    while ($Path) {
        if ([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::ReparsePoint) {
            throw "Redirected product path refused: $Path"
        }
        $Path = [IO.Path]::GetDirectoryName($Path)
    }
}

function Get-ProductRelease {
    # launcher-v1/src/Checks.cs pins the *installed* pair, then Update.cs uses
    # the remaining lines as an exact, nonrecursive desktop source allowlist.
    foreach ($name in 'Amadeus.Desktop.exe','Amadeus.Actions.dll') {
        $path = [IO.Path]::Combine($desktop, 'bin', $name)
        if ([IO.File]::Exists($path)) {
            Assert-ProductPath $path
            if ([Reflection.AssemblyName]::GetAssemblyName($path).Name -cne [IO.Path]::GetFileNameWithoutExtension($name)) {
                throw "Unexpected host assembly: $name"
            }
            (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        } elseif ($Portable) { throw "Missing portable assembly: $name" }
        else { 'absent' }
    }
    # Exactly two hashes. No source-tree rebuilds in a binary distribution.
    if ($Portable) { return }
    $names = Get-ChildItem -LiteralPath $desktop -File -Filter '*.cs' -Force | Sort-Object Name | ForEach-Object {
        if ($_.Name -cnotmatch '^[A-Za-z][A-Za-z0-9_.]*\.cs$' -or ($_.Attributes -band [IO.FileAttributes]::Hidden)) {
            throw 'Desktop source name or attributes incompatible with the two builders.'
        }
        Assert-ProductPath $_.FullName
        $_.Name
    }
    if ($names -cnotcontains 'Program.cs' -or $names -cnotcontains 'OrbitV2.g.cs') { throw 'Desktop source set incomplete.' }
    $names
}

function Get-LauncherInputs {
    # The independent launcher can change while an integration build is running.
    foreach ($path in (@($icon, $app, $adapter) + $sources)) {
        Assert-ProductPath $path
        (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    }
}

function Publish-ProductFile([string]$From, [string]$To) {
    if ([IO.File]::Exists($To)) {
        Assert-ProductPath $To
        if ([Reflection.AssemblyName]::GetAssemblyName($To).Name -cne 'Amadeus') {
            throw "Refusing to replace an unrelated executable: $To"
        }
        [IO.File]::Replace($From, $To, [System.Management.Automation.Language.NullString]::Value)
    } else { [IO.File]::Move($From, $To) }
}

foreach ($item in $PSScriptRoot, $desktop, $sync, $adapter) { Assert-ProductPath $item }
. $adapter
if (-not [IO.File]::Exists($csc)) { throw 'Windows x64 and .NET Framework 4.8 are required.' }
$python = (Get-Command -Name python.exe -CommandType Application | Select-Object -First 1).Source
& $python -I -S -B -X utf8 $sync --check
if ($LASTEXITCODE -ne 0) { throw 'Orbit v2 safety patch or v3 drift source mismatch.' }
$release = [string[]]@(Get-ProductRelease)
$inputs = @(Get-LauncherInputs)
foreach ($folder in ([IO.Path]::GetDirectoryName($output)), $output) {
    [IO.Directory]::CreateDirectory($folder) | Out-Null
    Assert-ProductPath $folder
}
$work = [IO.Path]::Combine($output, 'build-' + [Guid]::NewGuid().ToString('N'))
$exe = [IO.Path]::Combine($work, 'Amadeus.exe')
$installCopy = [IO.Path]::Combine($work, 'install.tmp')
$staged = [IO.Path]::Combine($work, 'Launcher.g.cs')
$resource = [IO.Path]::Combine($work, 'Release.txt')
[IO.Directory]::CreateDirectory($work) | Out-Null
Assert-ProductPath $work
try {
    [IO.File]::WriteAllLines($resource, $release, [Text.Encoding]::ASCII)
    $flags = @('/nologo','/platform:x64','/target:winexe','/main:Amadeus.Entry.Integrated','/langversion:5','/codepage:65001',
        '/optimize+','/warnaserror+','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
        '/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll',
        "/win32icon:$icon","/win32manifest:$app","/resource:$resource,Release.txt","/out:$exe")
    $compilerInputs = [string[]]$sources.Clone()
    $compilerInputs[0] = Write-AmadeusLauncherSource -Source $sources[0] -StagingDirectory $work
    if ($Portable) { $flags += '/define:AMADEUS_PORTABLE' }
    & $csc @flags $compilerInputs
    if ($LASTEXITCODE -ne 0 -or [Reflection.AssemblyName]::GetAssemblyName($exe).Name -cne 'Amadeus') {
        throw 'Launcher compilation failed.'
    }
    & $python -I -S -B -X utf8 $sync --check
    if ($LASTEXITCODE -ne 0 -or ($release -join ',') -cne (@(Get-ProductRelease) -join ',') -or
        ($inputs -join ',') -cne (@(Get-LauncherInputs) -join ',')) {
        throw 'Build inputs changed. Please rebuild before publishing.'
    }
    if ($Install) { [IO.File]::Copy($exe, $installCopy) }
    Publish-ProductFile $exe $target
    Write-Output "Launcher built with $($release.Length - 2) desktop source names and the launcher-v1 icon."
    if ($Install) {
        # Copy through a fresh file on the same volume so a failed publish
        # leaves both the test artifact and any existing root launcher intact.
        $entry = [IO.Path]::Combine($root, 'Amadeus.exe')
        Publish-ProductFile $installCopy $entry
        Write-Output 'Installed root Amadeus.exe only. Host and pending-update state are unchanged.'
    }
    Get-FileHash -LiteralPath $target -Algorithm SHA256
} finally {
    Assert-ProductPath $work
    foreach ($file in $exe, $resource, $installCopy, $staged) { if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) } }
    [IO.Directory]::Delete($work)
}
