param([switch]$PrepareUpdate, [switch]$CheckStage, [switch]$OnLaunch, [switch]$CheckExperience, [switch]$CompileOnly, [switch]$CheckDock, [switch]$CheckSystemDock, [switch]$PortableStage)
if ($PortableStage -and (-not $CompileOnly -or $PrepareUpdate -or $OnLaunch -or $CheckStage -or $CheckExperience -or $CheckDock -or $CheckSystemDock)) {
    throw 'PortableStage requires a separate, compile-only build tree.'
}
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
if ($OnLaunch) {
    foreach ($mode in 'Preview','Check') {
        [System.Threading.Mutex]$active = $null
        try {
            $exists = [System.Threading.Mutex]::TryOpenExisting("Local\Amadeus.Desktop.$mode", [ref]$active)
        } catch [System.UnauthorizedAccessException] {
            # A lock held by a different security context must also be respected.
            exit 3
        }
        if ($exists) {
            $active.Dispose()
            exit 3
        }
    }
}
function Get-AmadeusFileDigest([string]$Path) {
    # Keep double-click and nested cmd launches independent of PSModulePath.
    $hash = [System.Security.Cryptography.SHA256]::Create()
    try {
        $stream = [IO.File]::OpenRead($Path)
        try { return [BitConverter]::ToString($hash.ComputeHash($stream)).Replace('-', '') }
        finally { $stream.Dispose() }
    } finally { $hash.Dispose() }
}
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Requires Windows x64 with .NET Framework 4.8.' }
$version = '1.0.3537.50'
$expected = '5EA526BBD728ADDA0DA4D31219267E96460494A427E4894C4E09D9F320F4B9AA'
$cache = New-Item -ItemType Directory -Path '.cache' -Force
$out = New-Item -ItemType Directory -Path 'bin' -Force
if (($cache.Attributes -bor $out.Attributes) -band [IO.FileAttributes]::ReparsePoint) { throw 'Refusing redirected build directory.' }
$package = Join-Path $cache.FullName "WebView2.$version.nupkg"
if (-not (Test-Path -LiteralPath $package) -or (Get-AmadeusFileDigest $package) -ne $expected) {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -UseBasicParsing -Uri "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg" -OutFile $package -TimeoutSec 60
}
if ((Get-AmadeusFileDigest $package) -ne $expected) { throw 'Unexpected WebView2 package hash.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
# Stage both assemblies privately. Never rebuild the independent actions console
# or overwrite its DLL while it may be running.
$stageParent = if ($CheckStage -or $CheckExperience -or $CheckDock -or $CheckSystemDock) { $PSScriptRoot } else { $cache.FullName }
$stage = (New-Item -ItemType Directory -Path (Join-Path $stageParent ('build-' + [Guid]::NewGuid().ToString('N')))).FullName
$artifacts = @('Amadeus.build','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll',
    'WebView2Loader.dll','WebView2-LICENSE.txt','WebView2-NOTICE.txt','Amadeus.Actions.dll','Amadeus.Desktop.exe')
$gates = @()
try {
    $zip = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        foreach ($entryName in @('lib/net462/Microsoft.Web.WebView2.Core.dll',
            'lib/net462/Microsoft.Web.WebView2.WinForms.dll',
            'runtimes/win-x64/native/WebView2Loader.dll', 'LICENSE.txt', 'NOTICE.txt')) {
            $entry = $zip.GetEntry($entryName)
            $fileName = $entry.Name
            if ($fileName.EndsWith('.txt')) { $fileName = 'WebView2-' + $fileName }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $stage $fileName))
        }
    } finally { $zip.Dispose() }

    # Follow system-actions/run.ps1's library-only contract, including the private
    # Program adapter that permanently disables the DLL's host recycle path.
    $actions = Join-Path (Split-Path $PSScriptRoot -Parent) 'system-actions'
    $metadata = Join-Path $env:windir 'System32\WinMetadata'
    $source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Organization.cs'))
    $signature = 'internal sealed class Organization : IDisposable'
    if ([regex]::Matches($source, [regex]::Escape($signature)).Count -ne 1) { throw 'Organization contract changed.' }
    $generated = Join-Path $stage 'Organization.g.cs'
    [IO.File]::WriteAllText($generated, $source.Replace($signature, 'internal sealed partial class Organization : IDisposable'))
    $libSources = @($generated, 'SystemRequests.cs', 'ShellItems.cs')
    $libSources += 'Engine','Protocol','NativeText','Catalog','Agenda','Devices','Files','Motion','Windows' |
        ForEach-Object { Join-Path $actions "$_.cs" }
    $common = @('/nologo','/platform:x64','/optimize+','/codepage:65001','/langversion:5',
        '/r:System.Drawing.dll','/r:System.Web.Extensions.dll')
    if ($PortableStage) { $common += '/define:AMADEUS_PORTABLE' }
    & $compiler @common /target:library "/out:$stage\Amadeus.Actions.dll" /r:System.Management.dll /r:System.Runtime.dll /r:System.Security.dll "/r:$metadata\Windows.Foundation.winmd" "/r:$metadata\Windows.Media.winmd" $libSources
    if ($LASTEXITCODE -ne 0) { throw 'Local actions compilation failed.' }
    $sources = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | ForEach-Object FullName
    $sources += (Get-Item -LiteralPath '..\desktop-orbit\native\OrbitCatalog.cs').FullName
    $sources += (Get-Item -LiteralPath '..\desktop-orbit\native\OrbitHost.cs').FullName
    $sources += (Get-Item -LiteralPath '..\desktop-orbit\native\OrbitPicker.cs').FullName
    if ($PortableStage) {
        $sources = @($sources | Where-Object { [IO.Path]::GetFileName($_) -cne 'GsvPipe.cs' })
        $sources += (Get-Item -LiteralPath '..\distribution\PortableSpeech.cs').FullName
        $common += @('/r:System.Runtime.dll','/r:System.Runtime.WindowsRuntime.dll',
            "/r:$metadata\Windows.Foundation.winmd","/r:$metadata\Windows.Media.winmd","/r:$metadata\Windows.Storage.winmd")
    }
    & $compiler @common /target:winexe /win32manifest:app.manifest "/out:$stage\Amadeus.Desktop.exe" /r:Accessibility.dll /r:System.Windows.Forms.dll /r:System.Net.Http.dll "/r:LocalActions=$stage\Amadeus.Actions.dll" "/r:$stage\Microsoft.Web.WebView2.Core.dll" "/r:$stage\Microsoft.Web.WebView2.WinForms.dll" $sources
    if ($LASTEXITCODE -ne 0) { throw 'Desktop compilation failed.' }
    $pair = (Get-AmadeusFileDigest (Join-Path $stage 'Amadeus.Desktop.exe')) + "`n" + (Get-AmadeusFileDigest (Join-Path $stage 'Amadeus.Actions.dll'))
    [IO.File]::WriteAllText((Join-Path $stage 'Amadeus.build'), $pair, [Text.Encoding]::ASCII)
    if ($PortableStage) {
        $export = New-Item -ItemType Directory -Path (Join-Path $cache.FullName 'portable-bin')
        foreach ($name in $artifacts) {
            [IO.File]::Copy((Join-Path $stage $name), (Join-Path $export.FullName $name))
        }
    }
    if ($CompileOnly) { Write-Output 'Host compiled in isolation.'; return }

    if ($CheckDock) {
        $check = Start-Process -FilePath (Join-Path $stage 'Amadeus.Desktop.exe') -ArgumentList '--verify-dock' -WindowStyle Hidden -Wait -PassThru
        if ($check.ExitCode -ne 0) { throw "Dock verification failed. See integration/test-output/dock/verification.txt" }
        Write-Output 'Isolated Dock checks passed.'
        if (-not ($PrepareUpdate -or $CheckExperience -or $CheckStage -or $CheckSystemDock)) { return }
    }

    if ($CheckSystemDock) {
        $check = Start-Process -FilePath (Join-Path $stage 'Amadeus.Desktop.exe') -ArgumentList '--verify-system-dock' -WindowStyle Hidden -Wait -PassThru
        if ($check.ExitCode -ne 0) { throw "System Dock check failed ($($check.ExitCode)). See integration/test-output/native-desktop.txt" }
        Write-Output 'Interactive taskbar takeover and recovery passed.'
        if (-not ($PrepareUpdate -or $CheckExperience -or $CheckStage)) { return }
    }
    if ($CheckExperience) {
        $check = Start-Process -FilePath (Join-Path $stage 'Amadeus.Desktop.exe') -ArgumentList '--local','--desktop','--verify','--experience' -WindowStyle Hidden -Wait -PassThru
        if ($check.ExitCode -ne 0) { throw "Experience check failed ($($check.ExitCode)). See integration/test-output/native-experience.txt" }
        Write-Output 'Isolated desktop experience check passed.'
        if (-not $PrepareUpdate) { return }
    }
    if ($CheckStage) {
        # The regular offscreen contract suite mounts only on our own test parent.
        $check = Start-Process -FilePath (Join-Path $stage 'Amadeus.Desktop.exe') -ArgumentList '--verify','--placeholder' -WindowStyle Hidden -Wait -PassThru
        if ($check.ExitCode -ne 0) { throw "Offscreen verification failed ($($check.ExitCode)). See desktop/test-output/placeholder.txt" }
        Write-Output 'Staged binary passed the isolated host check.'
        if (-not $PrepareUpdate) { return }
    }

    # A live wallpaper must never be closed or replaced by the build. Mark the
    # next cold launch for a rebuild from sources. Never run a cached script or EXE.
    $pending = Join-Path $cache.FullName 'native-rebuild'
    if ($PrepareUpdate) {
        if (Test-Path -LiteralPath $pending) {
            if ((Get-Item -LiteralPath $pending).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw 'Refusing redirected marker.'
            }
        } else {
            [IO.File]::Open($pending, 'CreateNew', 'Write', 'None').Dispose()
        }
        Write-Output 'Source compiled. Cold launch will build after the current instance exits.'
        return
    }

    # Match Program.Main. Fail before publishing any change while either entry is
    # active. Check file locks as well, including other sessions and WebView2.
    foreach ($mode in 'Preview','Check') {
        $created = $false
        $gate = [Threading.Mutex]::new($true, "Local\Amadeus.Desktop.$mode", [ref]$created)
        if (-not $created) { $gate.Dispose(); throw 'Desktop is in use. Close it before updating.' }
        $gates += $gate
    }
    $changed = foreach ($name in $artifacts) {
        $dest = Join-Path $out.FullName $name
        if (Test-Path -LiteralPath $dest) {
            if ((Get-Item -LiteralPath $dest).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Refusing redirected output.' }
            if ((Get-AmadeusFileDigest $dest) -eq (Get-AmadeusFileDigest (Join-Path $stage $name))) { continue }
            [IO.File]::Open($dest, 'Open', 'ReadWrite', 'None').Dispose()
        }
        $name
    }
    foreach ($name in $changed) {
        [IO.File]::Copy((Join-Path $stage $name), (Join-Path $out.FullName $name), $true)
    }
    if ((Test-Path -LiteralPath $pending -PathType Leaf) -and
        -not ((Get-Item -LiteralPath $pending).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $pending
    }
    Write-Output 'Built bin\Amadeus.Desktop.exe'
} finally {
    foreach ($gate in $gates) { $gate.ReleaseMutex(); $gate.Dispose() }
    if ((Get-Item -LiteralPath $stage).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Refusing redirected build cleanup.' }
    foreach ($name in ($artifacts + 'Organization.g.cs')) {
        $file = Join-Path $stage $name
        if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file -Force }
    }
    [IO.Directory]::Delete($stage)
}
