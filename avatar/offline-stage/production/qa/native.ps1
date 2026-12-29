param(
 [ValidateSet('test-product','qa-product')][string]$Source='test-product',
 [ValidateSet('quick','bench','bench-old','sustain','responses','receipts','display','clock','speed','branches','full','all','legacy','missing')][string]$Mode='quick',
 [int]$Width=1600,[int]$Height=900,
 [ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Run='probe01'
)
$ErrorActionPreference='Stop'
$work=[IO.Directory]::GetParent($PSScriptRoot).FullName
$root=Join-Path $work $Source
$bin=Join-Path $root 'desktop\bin'
$proof=Join-Path $work ('assets\'+$Run)
[void][IO.Directory]::CreateDirectory($proof)
$target=Join-Path $bin 'PlayerCheck.exe'
$compiler=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$inputs=@('/nologo','/platform:x64','/langversion:5','/target:exe','/codepage:65001',"/out:$target",('/win32manifest:'+(Join-Path $root 'desktop\app.manifest')),('/r:'+(Join-Path $bin 'Microsoft.Web.WebView2.Core.dll')),'/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Web.Extensions.dll',(Join-Path $PSScriptRoot 'PlayerCheck.cs'))
& $compiler @inputs
if ($LASTEXITCODE -ne 0) {throw 'Player probe did not compile'}
$pass=@(('"'+$proof+'"'),$Mode,$Width,$Height)
$child=Start-Process -FilePath $target -WorkingDirectory $bin -ArgumentList $pass -WindowStyle Hidden -RedirectStandardOutput (Join-Path $proof 'stdout.txt') -RedirectStandardError (Join-Path $proof 'stderr.txt') -PassThru
$child.WaitForExit()
Get-Content -LiteralPath (Join-Path $proof 'stdout.txt') -Tail 13
Get-Content -LiteralPath (Join-Path $proof 'stderr.txt') -Tail 8
if (-not (Select-String -LiteralPath (Join-Path $proof 'stdout.txt') -Pattern 'PASS player' -Quiet)) {
    Get-Content -LiteralPath (Join-Path $proof 'stdout.txt') -TotalCount 6
    exit 1
}
exit 0
