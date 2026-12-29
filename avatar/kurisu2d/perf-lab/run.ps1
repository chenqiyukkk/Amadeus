[CmdletBinding()]
param([string[]]$Cases=@('blank','baseline'),[switch]$CompileOnly,[switch]$Layout,[switch]$Cadence,[switch]$First)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$desktop=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..\desktop'))
$compiler=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
function New-LabFolder([string]$Parent,[string]$Leaf) {
    $dir=[IO.Directory]::CreateDirectory((Join-Path $Parent $Leaf))
    if($dir.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Unexpected link"}
    $dir.FullName
}
$runs=New-LabFolder $PSScriptRoot 'runs'
$logs=New-LabFolder $PSScriptRoot 'logs'
if($Cadence){$Layout=$true;$logs=New-LabFolder $PSScriptRoot 'cadence'}
if($First){
    if($Cadence){throw 'Separate test modes'}
    $Layout=$true
    $logs=New-LabFolder (Join-Path $PSScriptRoot 'first-action') 'logs'
}
$oldTemp=$env:TEMP
$oldTmp=$env:TMP
try {
    foreach($name in $Cases) {
        if($First){
            if($name -cnotmatch '^(base|atlas|pose|motion|silent|caption|lead|auto|dialog|nocap|ready|soak)$'){throw "Unknown test"}
        }elseif($name -cnotmatch '^(blank|baseline|external|atlas|inline|baked|lean|compact|adaptive|viewport|surface)$'){throw "Unknown variant"}
        if($Layout -and $name -in 'blank','adaptive','viewport','surface'){throw "Layout test needs a native-size actor"}
        $id=[Guid]::NewGuid().ToString('N')
        $run=New-LabFolder $runs $id
        $env:TEMP=$env:TMP=New-LabFolder $run 'tmp'
        foreach($file in 'Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll','WebView2-LICENSE.txt','WebView2-NOTICE.txt'){
            [IO.File]::Copy((Join-Path $desktop "bin\$file"),(Join-Path $run $file),$false)
        }
        [IO.File]::WriteAllText((Join-Path $run 'case.txt'),$name)
        if($Layout){[IO.File]::WriteAllText((Join-Path $run 'layout.txt'),'72')}
        if($Cadence){[IO.File]::WriteAllText((Join-Path $run 'cadence.txt'),'1')}
        if($First){[IO.File]::WriteAllText((Join-Path $run 'first.txt'),'1')}
        $exe=Join-Path $run 'Bench.exe'
        $flags=@('/nologo','/platform:x64','/optimize+','/codepage:65001','/langversion:5','/target:winexe',
            "/out:$exe","/win32manifest:$desktop\app.manifest",'/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
            '/r:System.Web.Extensions.dll',"/r:$run\Microsoft.Web.WebView2.Core.dll","/r:$run\Microsoft.Web.WebView2.WinForms.dll")
        & $compiler @flags (Join-Path $PSScriptRoot 'Bench.cs') (Join-Path $PSScriptRoot 'GpuUsage.cs') (Join-Path $PSScriptRoot 'first-action\Probe.cs')
        if($LASTEXITCODE -ne 0){throw 'Lab compilation failed'}
        if($CompileOnly){Write-Output 'Compiled only';return}
        $passes=if($name -in 'dialog','nocap','ready'){@('fresh','reused')}else{@('fresh')}
        foreach($pass in $passes){
        $samples='samples.jsonl'
        if($pass -eq 'reused'){
            $samples='again.jsonl'
            [IO.File]::WriteAllText((Join-Path $run 'reuse.txt'),$id)
        }
        Write-Output "START $name $id $pass"
        $p=Start-Process -FilePath $exe -WorkingDirectory $run -WindowStyle Hidden -PassThru
        try {
            $limit=if($name -eq 'soak'){930000}else{100000}
            if(!$p.WaitForExit($limit)){
                if(!$p.HasExited){$p.Kill();[void]$p.WaitForExit(5000)}
                throw 'Lab timeout'
            }
            if($p.ExitCode -ne 0) {
                if(Test-Path -LiteralPath "$run\error.txt"){Get-Content -LiteralPath "$run\error.txt" -TotalCount 8}
                throw "Failed $name $id"
            }
        } finally {$p.Dispose()}
        $dest=Join-Path $logs ("{0:yyyyMMdd-HHmmss}-{1}-{2}.jsonl" -f (Get-Date),$name,$id.Substring(0,6))
        [IO.File]::Copy((Join-Path $run $samples),$dest,$false)
        $records=Get-Content -LiteralPath $dest |ForEach-Object {$_ | ConvertFrom-Json}
        if($records[-1].phase -ne 'end'){throw 'Incomplete sample'}
        $records |Where-Object {$_.phase -in @('idle12','gesture','paused','suspend','resume12')} |
            Select-Object name,phase,privateMiB,webMiB,cpuPct,fps,@{n='dedicated';e={$_.gpu.dedicatedMiB}},@{n='shared';e={$_.gpu.sharedMiB}} |
            Format-Table -AutoSize
        Start-Sleep -Milliseconds 850
        }
    }
}finally{$env:TEMP=$oldTemp;$env:TMP=$oldTmp}
