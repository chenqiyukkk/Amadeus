param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Proof)
$ErrorActionPreference="Stop"
$PSNativeCommandUseErrorActionPreference=$true
if(Test-Path -LiteralPath $Proof){throw 'New isolated gallery proof directory required'}
[void][IO.Directory]::CreateDirectory($Proof)
$src=Join-Path $Root 'desktop'
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
foreach($item in @(@('Conversation.cs','    internal sealed class Conversation'),@('AmbientLines.cs','    internal static class AmbientDesktop'))){
 $code=[IO.File]::ReadAllText((Join-Path $src $item[0]))
 $k=$code.IndexOf($item[1],[StringComparison]::Ordinal)
 if($k -lt 1){throw 'Unexpected controller layout'}
 [IO.File]::WriteAllText((Join-Path $Proof $item[0]),$code.Substring(0,$k)+'}',[Text.UTF8Encoding]::new($true))
}
foreach ($test in "GalleryCheck","GalleryMotion"){
 $target="$Proof\$test.exe"
 & $compiler /nologo /platform:x64 /langversion:5 /codepage:65001 "/out:$target" /target:exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll "$src\GestureBook.cs" "$src\GesturePosters.cs" "$Proof\Conversation.cs" "$Proof\AmbientLines.cs" "$PSScriptRoot\$test.cs"
 $child=Start-Process -FilePath $target -WorkingDirectory $Proof -ArgumentList ('"'+$Root+'"'),('"'+$Proof+'\'+$test+'"') -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput "$Proof\$test.txt" -RedirectStandardError "$Proof\$test-err.txt"
 Get-Content -LiteralPath "$Proof\$test.txt" -Tail 9
 if($child.ExitCode -ne 0){Get-Content "$Proof\$test-err.txt" -Tail 8;throw "Failed $test"}
}
