# Windows PowerShell 5.1 or newer. All downloads are fixed GitHub Release assets.
[CmdletBinding()]
param([string]$OfflineFolder)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = [IO.Path]::GetFullPath($PSScriptRoot)
$dest = Join-Path $root 'voice'
$base = 'https://github.com/chenqiyukkk/Amadeus/releases/download/v2026.12.30.1/'
$assets = [ordered]@{
    'Amadeus-Voice-20261230.1-CPU.zip' = '422eba7b8fa9e4f7b709cb63d961c1d3e9a737c38acff40cc4a08c65e0a57562'
    'Amadeus-Voice-20261230.1-Encoders.zip' = 'a6c98e3c5aa0247cc35ff08823edf38a5203b6171f1475c5ca01e55cec03bf5c'
    'Amadeus-Voice-20261230.1-Synthesis.zip' = 'ff4f78aadb849eec390a2591f0a6c88a526d8acb8db080b6e4f66de5d2a926ee'
}
function Test-VoiceFile([string]$Path,[string]$Digest) {
    if (-not [IO.File]::Exists($Path)) {return $false}
    if ([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::ReparsePoint) {throw 'Unexpected link.'}
    # Windows PowerShell can inherit a PowerShell 7 module path without Get-FileHash.
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $stream = [IO.File]::OpenRead($Path)
        try {return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') -eq $Digest}
        finally {$stream.Dispose()}
    } finally {$sha.Dispose()}
}
function Move-InvalidVoiceCache([string]$Path) {
    if ([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::ReparsePoint) {throw 'Unexpected cache link.'}
    [IO.File]::Move($Path,($Path+'.invalid-'+[guid]::NewGuid().ToString('N')))
}
function Get-VoiceArchive([string]$Name,[string]$Partial,[string]$Digest) {
    if (Test-VoiceFile $Partial $Digest) {return}
    $resume = [IO.File]::Exists($Partial) -and (Get-Item -LiteralPath $Partial -Force).Length -gt 0
    while ($true) {
        $range = @()
        if ($resume) {$range = @('--continue-at','-')}
        Write-Host "Downloading $Name from GitHub. To resume, run this installer again."
        $http = & $curl -q --fail --location --proto '=https' --proto-redir '=https' --retry 3 --connect-timeout 30 @range --write-out '%{http_code}' --output $Partial ($base+$Name)
        $code = $LASTEXITCODE
        # A full or corrupt prefix can be unsatisfiable. Retry from scratch
        # once, retaining the suspect bytes. Preserve partials on outages.
        if ($code -ne 0 -and !($resume -and ($code -in 33,36 -or $http -eq '416'))) {
            throw "Download interrupted. You can also put all three release voice ZIPs next to Install-Voice.cmd."
        }
        if (Test-VoiceFile $Partial $Digest) {return}
        if ([IO.File]::Exists($Partial)) {Move-InvalidVoiceCache $Partial}
        if (!$resume) {throw "SHA-256 mismatch for $Name. Re-run to download a fresh copy."}
        $resume = $false
    }
}
$required = 'python\python.exe','worker.py','engine.py','gsv\GPT_SoVITS\pretrained_models\s1v3.ckpt'
if ([IO.Directory]::Exists($dest)) {
    if ([IO.File]::GetAttributes($dest) -band [IO.FileAttributes]::ReparsePoint) {throw 'Unexpected voice link.'}
    foreach ($file in $required + 'version.txt') {
        if (![IO.File]::Exists((Join-Path $dest $file))) {throw 'Incomplete voice folder left untouched. Use a fresh Amadeus directory.'}
    }
    if ([IO.File]::ReadAllText("$dest\version.txt").Trim() -eq '20261230.1') {
        Write-Host 'Amadeus voice 20261230.1 is already installed.'
        return
    }
    throw 'Existing voice folder left untouched. Use a fresh Amadeus directory.'
}
foreach ($digest in $assets.Values) {
    if ($digest -notmatch '^[0-9a-f]{64}$') {throw 'Missing release hashes. Use the published installer.'}
}
$prompt = Join-Path $root 'conversation\.voice_cache\gsv-v5turbo-v1\companion.lines.18.ja-JP.wav'
if (!(Test-VoiceFile $prompt '0eafc6a675d052543772b3bef9b1690160822e6631cb7dc2e5f6403276ae8bbe')) {
    throw 'Missing or changed A voice sample. Extract the complete 20261230.1 application ZIP first.'
}
if ($root.Length -gt 72) {throw 'Choose a shorter local folder, for example D:\Apps\Amadeus.'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$curl = [IO.Path]::Combine([Environment]::SystemDirectory,'curl.exe')
$cache = Join-Path $root '.voice-download'
$stage = Join-Path $root ('.voice-' + [guid]::NewGuid().ToString('N').Substring(0,10))
$null = [IO.Directory]::CreateDirectory($cache)
if ([IO.File]::GetAttributes($cache) -band [IO.FileAttributes]::ReparsePoint) {throw 'Unexpected cache link.'}
$guard = [IO.File]::Open((Join-Path $cache 'install.lock'),'OpenOrCreate','ReadWrite','None')
$created = [Collections.Generic.List[string]]::new()
try {
    if ([IO.Directory]::Exists($dest) -or (Test-Path -LiteralPath $stage)) {throw 'Installation folder already exists.'}
    $paths = @()
    foreach ($name in $assets.Keys) {
        $local = if ($OfflineFolder) {Join-Path $OfflineFolder $name} else {Join-Path $root $name}
        if ([IO.File]::Exists($local) -or $OfflineFolder) {
            $path = $local
        } else {
            $path = Join-Path $cache $name
            if (!(Test-VoiceFile $path $assets[$name])) {
                $partial = "$path.part"
                if ((Test-Path -LiteralPath $partial) -and
                    ([IO.File]::GetAttributes($partial) -band [IO.FileAttributes]::ReparsePoint)) {throw 'Unexpected download link.'}
                Get-VoiceArchive $name $partial $assets[$name]
                if ([IO.File]::Exists($path)) {Move-InvalidVoiceCache $path}
                [IO.File]::Move($partial,$path)
            }
            $created.Add($path)
        }
        if (!(Test-VoiceFile $path $assets[$name])) {throw "Missing or invalid ZIP: $name"}
        $paths += $path
        Write-Host "Verified $name"
    }
    $null = [IO.Directory]::CreateDirectory($stage)
    foreach ($path in $paths) {
        Write-Host ('Unpacking ' + [IO.Path]::GetFileName($path))
        [IO.Compression.ZipFile]::ExtractToDirectory($path,$stage)
    }
    foreach ($file in $required) {
        if (![IO.File]::Exists((Join-Path $stage $file))) {throw "Incomplete installation: $file"}
    }
    [IO.File]::WriteAllText((Join-Path $stage 'version.txt'),'20261230.1',[Text.Encoding]::ASCII)
    [IO.Directory]::Move($stage,$dest)
    Write-Host 'A voice is ready. Use Japanese or Mandarin in Amadeus. No restart is required.'
    foreach ($path in $created) {
        if ([IO.Path]::GetDirectoryName($path) -eq $cache -and (Test-VoiceFile $path $assets[[IO.Path]::GetFileName($path)])) {
            [IO.File]::Delete($path)
        }
    }
} finally {
    $guard.Dispose()
    if ([IO.Directory]::Exists($stage)) {Write-Warning "Unfinished installation left in $stage. The active application is unchanged."}
}
