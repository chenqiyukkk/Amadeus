param([switch]$CompileOnly, [switch]$Samples)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$desktop = Join-Path $root 'desktop'
$native = Join-Path $root 'design-system-v2\native'
$out = New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot '.check')
if ($out.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Refusing redirected output.' }
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$bin = Join-Path $desktop 'bin'

# Reuse the real host's ChatBook, with no duplicate state or test replacements.
$chat = [IO.File]::ReadAllText((Join-Path $desktop 'NativeChat.cs'))
$cut = $chat.IndexOf('internal sealed class NativeChat : Form', [StringComparison]::Ordinal)
if ($cut -le 0 -or !$chat.Substring(0, $cut).Contains('internal sealed class ChatBook')) {
    throw 'Check the production ChatBook definition before adapting this build.'
}
$book = Join-Path $out.FullName 'ChatBook.g.cs'
[IO.File]::WriteAllText($book, $chat.Substring(0, $cut) + "}`n")

# The read-only property is the only production integration change to DesktopGlass.
$glass = [IO.File]::ReadAllText((Join-Path $desktop 'DesktopGlass.cs'))
$marker = 'internal static int Revision'
$getter = @'
internal static System.Collections.Generic.KeyValuePair<Rectangle, Bitmap> ClearScene {
            get { return new System.Collections.Generic.KeyValuePair<Rectangle, Bitmap>(screen, texture); }
        }
'@
if ($glass.IndexOf($marker) -lt 0 -or $glass.IndexOf($marker) -ne $glass.LastIndexOf($marker)) {
    throw 'Check the production DesktopGlass definition before adapting this build.'
}
$surface = Join-Path $out.FullName 'DesktopGlass.g.cs'
if ($Samples) {
    # In the test copy only, feed the PNG stream at the exact decoding boundary
    # after ExecuteScriptAsync. Leave the original sampler and its guards intact.
    $first = $glass.IndexOf('using(var input=new MemoryStream(data,false))', [StringComparison]::Ordinal)
    $last = $glass.IndexOf('NativeReport.Write("glass source=local-canvases', [StringComparison]::Ordinal)
    if ($first -lt 0 -or $last -le $first) { throw 'DesktopGlass PNG decoding changed.' }
    $decode = $glass.Substring($first, $last - $first).TrimEnd()
    if (!$decode.Contains('texture=next; screen=bounds; ++Revision;')) { throw 'Review DesktopGlass revision logic.' }
    $getter += @"

        internal static string CheckCaptureScript { get { return capture; } }
        internal static void InjectCheckSample(byte[] data, Rectangle bounds) {
            if(!Program.NativeTest || !Program.Verify || !Program.WallCheck ||
               System.Windows.Forms.SystemInformation.VirtualScreen.IntersectsWith(bounds))
                throw new InvalidOperationException("Expected isolated sample");
            $decode
            }
        }
"@
    $surface = Join-Path $out.FullName 'DesktopGlass.samples.g.cs'
}
[IO.File]::WriteAllText($surface, $glass.Replace($marker, $getter.TrimEnd() + "`n        " + $marker))

$sources = @(Get-ChildItem -LiteralPath $desktop -File -Filter '*.cs' |
    Where-Object { $_.Name -notin @('DesktopGlass.cs', 'NativeChat.cs') } |
    ForEach-Object FullName)
foreach ($source in 'OrbitCatalog.cs','OrbitHost.cs','OrbitPicker.cs') {
    $sources += Join-Path $root "desktop-orbit\native\$source"
}
$sources += $book, $surface, (Join-Path $PSScriptRoot 'NativeChat.cs'), (Join-Path $PSScriptRoot 'tests\AdapterChecks.cs')
$sources += Get-ChildItem -LiteralPath $native -File -Filter '*.cs' | ForEach-Object FullName
$exe = Join-Path $out.FullName 'AdapterChecks.exe'
$flags = @('/nologo', '/target:exe', '/main:Amadeus.AdapterChecks', '/langversion:5',
    '/codepage:65001', '/platform:x64', '/optimize+', "/out:$exe", "/win32manifest:$desktop\app.manifest",
    '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll',
    '/r:Accessibility.dll', '/r:System.Net.Http.dll', "/r:LocalActions=$bin\Amadeus.Actions.dll",
    "/r:$bin\Microsoft.Web.WebView2.Core.dll", "/r:$bin\Microsoft.Web.WebView2.WinForms.dll")
if ($Samples) {
    $sources += Join-Path $root 'design-system-v2\preview\Samples.cs'
    $flags += '/define:ADAPTER_SAMPLES'
    $proof = Join-Path $root 'design-system-v2\proof'
    $folder = New-Item -ItemType Directory -Force -Path $proof
    if ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Refusing redirected proof directory.' }
    foreach ($name in 'adapter-host.png','adapter-light.png','adapter-busy.png','adapter.txt') {
        $artifact = Join-Path $proof $name
        if ((Test-Path -LiteralPath $artifact) -and ((Get-Item -LiteralPath $artifact).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Refusing redirected proof artifact.'
        }
    }
}
$oldTmp = $env:TMP
$oldTemp = $env:TEMP
try {
    $env:TMP = $env:TEMP = $out.FullName
    & $compiler @flags @sources
    if ($LASTEXITCODE -ne 0) { throw 'Adapter compile failed.' }
    Write-Output 'Compiled the complete desktop source set with the ClearChat adapter. Entry point = AdapterChecks.'
    if (!$CompileOnly) {
        & $exe
        if ($LASTEXITCODE -ne 0) { throw 'Offscreen adapter checks failed.' }
    }
} finally {
    $env:TMP = $oldTmp
    $env:TEMP = $oldTemp
}
