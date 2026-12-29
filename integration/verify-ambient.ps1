# Compile the production scheduler and State classes without entering the desktop host.
$ErrorActionPreference='Stop'
$root=[IO.Directory]::GetParent($PSScriptRoot).FullName
$stage=New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('amadeus-asides-'+[guid]::NewGuid().ToString('N')))
$parts=@{
    'AmbientLines.cs'='    internal sealed partial class ControlWindow'
    'Conversation.cs'='    internal sealed class Conversation'
}
$inputs=@()
foreach ($name in $parts.Keys) {
    $text=[IO.File]::ReadAllText((Join-Path $root ('desktop\'+$name)))
    $cut=$text.IndexOf($parts[$name], [StringComparison]::Ordinal)
    if($cut -le 0){throw "Unable to isolate $name"}
    $target=Join-Path $stage.FullName $name
    [IO.File]::WriteAllText($target,$text.Substring(0,$cut)+'}',[Text.UTF8Encoding]::new($true))
    $inputs+=$target
}
$inputs+=Join-Path $root 'desktop\NativeInvite.cs'
$inputs+=@('ActorDrop.cs','ActorDropMenu.cs','ActorDropRecycle.cs') | ForEach-Object {Join-Path $root ('desktop\'+$_)}
$harness=Join-Path $PSScriptRoot 'AmbientChecks.cs'
$exe=Join-Path $stage.FullName 'CheckAmbient.exe'
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:exe /platform:x64 /r:System.Drawing.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /out:$exe $inputs $harness
if($LASTEXITCODE -ne 0){throw 'Failed to compile ambient checks.'}
& $exe
if($LASTEXITCODE -ne 0){throw 'Ambient checks failed.'}
