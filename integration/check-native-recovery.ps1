$ErrorActionPreference = 'Stop'
$src = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\desktop\LayerRecovery.cs'))
$suite = @'
namespace Amadeus {
 public static class RecoveryChecks {
  public static string[] Run() {
   var log = new System.Collections.Generic.List<string>();
   foreach(string row in new[]{"11:R","00000:W","0122:R","110:S","01201:W","0c11:S",
     "1m11:S","1b1:R","bbbbbbbbbb:S","0000000000:S","0000000011:R","1c:S","1m:S"}) {
    var gate = new LayerRecovery();
    string result = "";
    foreach(char ch in row.Split(':')[0]) {
     var worker = new IntPtr(ch=='1'||ch=='b'?1:ch=='2'?2:0);
     result = gate.Observe(ch!='m',ch=='c',worker,ch=='b').ToString().Substring(0,1);
    }
    if(!row.EndsWith(":"+result)) throw new InvalidOperationException("Recovery scenario: "+row);
    log.Add("PASS "+row);
   }
   return log.ToArray();
  }
 }
}
'@
Add-Type -TypeDefinition ($src + [Environment]::NewLine + $suite)
$result = @((Get-Date -Format o),'Policy only. 0=unavailable 1/2=free HWND c=conflict m=changed monitor b=busy. W=wait S=stop R=recreate.')
$result += [Amadeus.RecoveryChecks]::Run()
$result | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'test-output\native-recovery.txt') -Encoding utf8
$result
