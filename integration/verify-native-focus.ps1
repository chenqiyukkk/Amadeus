# Explicit, bounded real-Explorer test for this internal panel only.
# Run in a fresh local session after reviewing the exact project build.
param([switch]$AllowTemporaryMount,[switch]$InstallReviewedUpdate,[switch]$RootExe)
$ErrorActionPreference='Stop'
if(!$AllowTemporaryMount){throw 'Must explicitly opt into a temporary Explorer mount.'}
if($RootExe -and $InstallReviewedUpdate){throw 'The GUI diagnostic never installs or commits updates.'}
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$lines=@()
$proof='integration/test-output/native-'+(Get-Date -Format yyyyMMdd-HHmmss)
New-Item -ItemType Directory -Path $proof -ErrorAction Stop | Out-Null
Write-Output ("Verification folder: "+$proof)
function Test-AvailableShell {
    $view=& .\integration\inspect-desktop.ps1 -Live
    if(($view -match 'monitors=1 .*shellForeground=False remote=0 foregroundPresent=True foregroundVisible=True').Count -ne 1 -or ($view -match 'other-host|Known host|Project process=').Count -gt 0 -or (Get-Process -Name 'Amadeus','Amadeus.Desktop','webwallpaper64' -ErrorAction SilentlyContinue)) {throw 'Existing host, display or foreground not safe.'}
    if(($view -match '^  WorkerW .*owner=shell .*rect=3200x2000@0,0 visible=True').Count -ne 1 -or ($view -match '^  SHELLDLL_DefView .*owner=shell .*visible=True').Count -ne 1){throw 'Ambiguous background layer.'}
}
$until=[DateTime]::UtcNow.AddSeconds(65)
$quiet=0
while($quiet -lt 12 -and [DateTime]::UtcNow -lt $until){
  $active=@(Get-Process -Name 'Amadeus','Amadeus.Desktop' -ErrorAction SilentlyContinue)
  if($active.Count -eq 0){$quiet++}else{
    if($active|Where-Object {!$_.Path -or $_.Path -notlike ((Get-Location).Path+'\launcher-v1\*')}){throw 'Other Amadeus instance. No test.'}
    $quiet=0
  }
  Start-Sleep -Milliseconds 270
}
if($quiet -lt 12){throw 'Still busy. No test.'}
Test-AvailableShell
$entry=(Get-Item Amadeus.exe).FullName
$lines+="entry="+(Get-FileHash -LiteralPath $entry).Hash
foreach($param in '--check','--check-build'){
  $child=Start-Process -FilePath $entry -ArgumentList $param -WindowStyle Hidden -Wait -PassThru
  $lines+=((Get-Date -Format o)+" "+$param+" exit="+$child.ExitCode)
  if(($param -eq '--check' -and $child.ExitCode -ne (10*[int]$InstallReviewedUpdate.IsPresent)) -or ($param -eq '--check-build' -and $child.ExitCode -ne 0)){throw 'Preflight failed.'}
}
Test-AvailableShell
$program=if($RootExe){$entry}else{(Resolve-Path .\Start-Amadeus.cmd).Path}
$lines+=((Get-Date -Format o)+" "+[IO.Path]::GetFileName($program)+" --verify-native")
if([bool](Test-Path desktop/.cache/native-rebuild) -ne [bool]$InstallReviewedUpdate){throw 'Unexpected pending state.'}
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class ForegroundWitness {
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint proc);
 public static bool IsOwnedBy(int id) { uint owner; GetWindowThreadProcessId(GetForegroundWindow(),out owner);return owner==id; }
}
'@
$fg=[ForegroundWitness]::GetForegroundWindow()
foreach($i in 1..20){Start-Sleep -Milliseconds 130;if([ForegroundWitness]::GetForegroundWindow() -ne $fg){throw 'Foreground changing, no test'}}
Test-AvailableShell
if([ForegroundWitness]::GetForegroundWindow() -ne $fg){throw 'Foreground changed, no test'}
$started=[DateTime]::UtcNow
$entryJob=Start-Process -FilePath $program -ArgumentList '--verify-native' -PassThru -WindowStyle Hidden
$meter=[Diagnostics.Stopwatch]::StartNew()
$observations=@()
$prior='';$ticks=0;$owned=0;$stable=0
while(!$entryJob.WaitForExit(145) -and $meter.ElapsedMilliseconds -lt 62000){
    $proc=@(Get-Process -Name Amadeus.Desktop -ErrorAction SilentlyContinue)
    if($proc.Count -ne 1 -or $proc[0].Path -ne (Resolve-Path desktop/bin/Amadeus.Desktop.exe).Path){continue}
    $appId=$proc[0].Id
    $same=([ForegroundWitness]::GetForegroundWindow() -eq $fg)
    $ours=[ForegroundWitness]::IsOwnedBy($appId)
    if($ours){$owned++}
    if($same){$stable++}
    $ticks++
    $obs="projectPid=$appId foregroundSame=$same foregroundIsHost=$ours "+[Amadeus.ShellProbe]::Live($appId,$false)
    if($obs -ne $prior){$observations+=((Get-Date -Format o)+" t="+$meter.ElapsedMilliseconds+" "+$obs);$prior=$obs}
}
$observations+="count=$ticks same=$stable hostForeground=$owned"
$observations|Set-Content -LiteralPath "$proof/native-witness.txt" -Encoding utf8
$observations|Select-Object -Last 2
$code=$entryJob.ExitCode
$lines+=((Get-Date -Format o)+" --verify-native exit="+$code)
foreach($name in 'Amadeus.Desktop.exe','Amadeus.Actions.dll'){$lines+=$name+' SHA256='+(Get-FileHash -LiteralPath "desktop/bin/$name").Hash}
$lines+="pending="+(Test-Path desktop/.cache/native-rebuild)
$app=Start-Process -FilePath $entry -ArgumentList '--check' -WindowStyle Hidden -Wait -PassThru
$lines+="after --check exit="+$app.ExitCode
$lines |Set-Content -LiteralPath "$proof/native-entry.txt" -Encoding utf8
$lines
& .\integration\inspect-desktop.ps1 -Live |Set-Content -LiteralPath "$proof/native-after.txt" -Encoding utf8
$log=Get-Item integration/test-output/native-desktop.txt
if($log.LastWriteTimeUtc -lt $started){throw 'No new host proof available'}
Get-Content -LiteralPath $log.FullName -Tail 10
foreach($name in 'native-desktop.txt','native-attached.png','native-attached-subtitles.png'){
    $file=Get-Item -LiteralPath "integration/test-output/$name" -ErrorAction SilentlyContinue
    if($file -and $file.LastWriteTimeUtc -ge $started){Copy-Item -LiteralPath $file.FullName -Destination $proof}
}
if($entryJob.HasExited -ne $true -or $code -ne 0 -or $app.ExitCode -ne 0 -or $ticks -lt 5 -or
   $stable -ne $ticks -or $owned -gt 0 -or [ForegroundWitness]::GetForegroundWindow() -ne $fg -or
   !($observations -match 'Live project host verified') -or
   !(Select-String -LiteralPath $log.FullName -SimpleMatch "process=$appId manager=" -Quiet) -or
   !(Select-String -LiteralPath $log.FullName -SimpleMatch "PASS native desktop." -Quiet)){
    throw 'Native proof incomplete or unstable. Review host and witness together.'
}
Write-Output 'PASS native focus and layer witness'
exit 0
