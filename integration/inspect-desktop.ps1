# Read only. No titles, desktop filenames, command lines or input.
# Optional color check returns match counts only for the exposed project background.
param([switch]$Live,[switch]$CheckBackground)
$ErrorActionPreference = 'Stop'
if (-not ('Amadeus.ShellProbe' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
namespace Amadeus {
 public static class ShellProbe {
  [StructLayout(LayoutKind.Sequential)] struct Rect { public int l,t,r,b;
   public override string ToString(){return (r-l)+"x"+(b-t)+"@"+l+","+t;} }
  [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint cmd);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint proc);
  [DllImport("user32.dll")] static extern uint GetWindowLongW(IntPtr h,int idx);
  [DllImport("user32.dll")] static extern int GetClassNameW(IntPtr h,[MarshalAs(UnmanagedType.LPWStr)] StringBuilder s,int n);
  [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpi);
  [DllImport("user32.dll")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr h);
  [DllImport("user32.dll")] static extern int GetAwarenessFromDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
  [StructLayout(LayoutKind.Sequential)] struct Point { public int x,y; }
  [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
  [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
  [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h,out uint key,out byte alpha,out uint flags);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,uint id,out uint cloak,uint size);
  delegate bool WinProc(IntPtr h, IntPtr p);
  [DllImport("user32.dll")] static extern bool EnumWindows(WinProc callback,IntPtr p);
  [DllImport("user32.dll")] static extern int GetSystemMetrics(int id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent,IntPtr after,string type,string title);
  static uint Pid(IntPtr h){uint n; GetWindowThreadProcessId(h,out n);return n;}
  static string Kind(IntPtr h){var s=new StringBuilder(90);GetClassNameW(h,s,90);return s.ToString();}
  [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
  [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
  [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc, int x, int y);
  static string Background(IntPtr root, IntPtr list, IntPtr layer, Rect r,uint app) {
   if(GetForegroundWindow()!=root || GetSystemMetrics(80)!=1 || !IsWindowVisible(layer))
    return "skip: desktop is not exposed on a single monitor";
   int tested=0,matches=0;
   IntPtr dc=GetDC(IntPtr.Zero);
   if(dc==IntPtr.Zero) return "skip: no display DC";
   try {
    // Fixed points on the flat background away from the center, taskbar and left icon columns.
    // Never copy the framebuffer, persist pixels, or sample a covered application.
    for(int i=7;i<=9;i++) for(int j=2;j<=7;j++) {
     Point point=new Point{x=r.l+(r.r-r.l)*i/10,y=r.t+(r.b-r.t)*j/10};
     if(GetForegroundWindow()!=root || Pid(layer)!=app || !IsWindowVisible(layer) ||
        GetParent(layer)!=root || WindowFromPoint(point)!=list) continue;
     uint c=GetPixel(dc,point.x,point.y);
     if(c==0xffffffff || GetForegroundWindow()!=root || WindowFromPoint(point)!=list)continue;
     tested++;
     if(Math.Abs((int)(c&255)-60)<=8 && Math.Abs((int)((c>>8)&255)-85)<=8 && Math.Abs((int)((c>>16)&255)-105)<=8)matches++;
    }
    return "visible background matches #3c5569 (+/-8): "+matches+"/"+tested+"; aggregate only";
   } finally { ReleaseDC(IntPtr.Zero,dc); }
  }
  public static string Live(uint app,bool checkBackground) {
   IntPtr old=SetThreadDpiAwarenessContext(new IntPtr(-4));
   try {
    IntPtr root=GetShellWindow(), view=FindWindowExW(root,IntPtr.Zero,"SHELLDLL_DefView",null);
    IntPtr list=FindWindowExW(view,IntPtr.Zero,"SysListView32",null), layer=GetWindow(view,2);
    IntPtr worker=GetWindow(layer,2), web=GetWindow(layer,5);
    uint shell=Pid(root), key,flags,cloak; byte alpha;
    if (shell==0||app==0||shell==app||Pid(list)!=shell||Pid(view)!=shell||Pid(worker)!=shell||
     Pid(layer)!=app||GetParent(layer)!=root||Kind(worker)!="WorkerW"||Pid(web)!=app)
     return "No validated project layer. No UI action taken.";
    int hits=0,other=0,normal=0,tools=0;
    Rect r; GetWindowRect(layer,out r);
    for(int i=1;i<10;i++) for(int j=1;j<6;j++) {
     IntPtr h=WindowFromPoint(new Point{x=r.l+(r.r-r.l)*i/10,y=r.t+(r.b-r.t)*j/6});
     if(h==list) hits++;
     if(Pid(h)==app) other++;
    }
    var ownWindows=new StringBuilder();
    bool ok=EnumWindows(delegate(IntPtr h,IntPtr p) {
     if(Pid(h)==app && IsWindowVisible(h)) {
      Rect box; GetWindowRect(h,out box);
      ownWindows.Append(" ownClass="+Kind(h)+" rect="+box+" owner="+GetWindow(h,4)+" ex=0x"+GetWindowLongW(h,-20).ToString("X"));
      if((GetWindowLongW(h,-20)&0x40080)==0x80)tools++;else normal++;
     }
     return true;
    },IntPtr.Zero);
    bool opaque=GetLayeredWindowAttributes(layer,out key,out alpha,out flags)&&alpha==255&&(flags&2)!=0;
    bool uncloaked=DwmGetWindowAttribute(root,14,out cloak,4)==0&&cloak==0;
    return "Live project host verified. Progman[DefView>Amadeus>WorkerW] layer="+layer+" visible="+IsWindowVisible(layer)+
     " webViewVisible="+IsWindowVisible(web)+" alpha255="+opaque+" rootUncloaked="+uncloaked+
     " listEnabled="+IsWindowEnabled(list)+" foregroundIsDesktop="+(GetForegroundWindow()==root)+
     " enum="+ok+" topLevelOrdinary="+normal+" topLevelTools="+tools+
     " WindowFromPointList="+hits+"/45 WindowFromPointApp="+other+"/45. "+
     (checkBackground && opaque && uncloaked && hits==45 && other==0 && IsWindowVisible(web)
        ? Background(root,list,layer,r,app) : "No input or pixels collected.")+ownWindows.ToString();
   } finally {if(old!=IntPtr.Zero)SetThreadDpiAwarenessContext(old);}
  }
  static void Row(List<string> rows,IntPtr h,int depth,uint owner) {
   Rect r;GetWindowRect(h,out r);
   var kind=Kind(h);
   uint pid=Pid(h);
   bool shell=pid==owner;
   if(!shell && kind!="Progman" && kind!="WorkerW" && kind!="Shell_TrayWnd" && kind!="Shell_SecondaryTrayWnd") kind="other-host";
   rows.Add(new string(' ',2*depth)+kind+" hwnd="+h+" owner="+(shell?"shell":"other")+
     " parent="+GetParent(h)+" rect="+r+" visible="+IsWindowVisible(h)+" style=0x"+GetWindowLongW(h,-16).ToString("X")+
     " ex=0x"+GetWindowLongW(h,-20).ToString("X")+" awareness="+GetAwarenessFromDpiAwarenessContext(GetWindowDpiAwarenessContext(h)));
   if(depth>2||!shell||kind=="Shell_TrayWnd"||kind=="Shell_SecondaryTrayWnd")return;
   IntPtr child=GetWindow(h,5);
   for(int i=0;i<36&&child!=IntPtr.Zero;i++,child=GetWindow(child,2))Row(rows,child,depth+1,owner);
  }
  public static string[] Inspect() {
   var rows=new List<string>();IntPtr old=SetThreadDpiAwarenessContext(new IntPtr(-4));
   try {
    IntPtr h=GetShellWindow();uint pid=Pid(h);
    var fg=GetForegroundWindow();
    rows.Add("monitors="+GetSystemMetrics(80)+" shell="+h+" shellPid="+pid+" shellForeground="+(pid!=0 && Pid(fg)==pid)+" remote="+GetSystemMetrics(4096)+
     " foregroundPresent="+(fg!=IntPtr.Zero)+" foregroundVisible="+(fg!=IntPtr.Zero&&IsWindowVisible(fg)));
    if(h==IntPtr.Zero)return rows.ToArray();
    foreach(string kind in new[]{"Progman","WorkerW","Shell_TrayWnd","Shell_SecondaryTrayWnd"}) {
     IntPtr top=IntPtr.Zero;
     for(int n=0;n<64;n++) {
      top=FindWindowExW(IntPtr.Zero,top,kind,null); if(top==IntPtr.Zero)break;
      if(top==h || IsWindowVisible(top) || kind=="WorkerW"&&FindWindowExW(top,IntPtr.Zero,"SHELLDLL_DefView",null)!=IntPtr.Zero)
       Row(rows,top,0,pid);
     }
    }
   } finally {if(old!=IntPtr.Zero)SetThreadDpiAwarenessContext(old);}
   return rows.ToArray();
  }
 }
}
'@
}
$result = @((Get-Date -Format o),'Read-only Explorer tree, top sibling first, no user content.')
$result += [Amadeus.ShellProbe]::Inspect()
foreach ($program in @('wallpaper32','wallpaper64','webwallpaper32','wallpaperengine','Lively','Lively.UI.WinUI','Amadeus.Desktop')) {
    $found = @(Get-Process -Name $program -ErrorAction SilentlyContinue)
    if ($found.Count -gt 0) { $result += "Known host $program instances=$($found.Count)" }
}
if ($Live) {
    $expected = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\desktop\bin\Amadeus.Desktop.exe')).Path
    $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
    $pending = Test-Path -LiteralPath (Join-Path $PSScriptRoot '..\desktop\.cache\native-rebuild')
    $result += "Probe session=$session coldBuildPending=$pending"
    $instance = @(Get-Process -Name Amadeus.Desktop -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $expected })
    foreach ($project in $instance) {
        $result += "Project process=$($project.Id) session=$($project.SessionId) start=$($project.StartTime.ToString('o'))"
    }
    if ($instance.Count -eq 1 -and $instance[0].SessionId -eq $session) {
        $result += [Amadeus.ShellProbe]::Live($instance[0].Id,[bool]$CheckBackground)
        $result += "Disk exe build=$([IO.File]::GetLastWriteTime($expected).ToString('o')) sha256=$((Get-FileHash -LiteralPath $expected).Hash)"
    } else {
        $result += 'Project instance not uniquely identified in this session. This does not prove the slot is free.'
    }
    $result | Add-Content -LiteralPath (Join-Path $PSScriptRoot 'test-output\shell-live.txt') -Encoding utf8
} else {
    $result | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'test-output\shell-preflight.txt') -Encoding utf8
}
$result
