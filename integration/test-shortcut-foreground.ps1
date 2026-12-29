# In-memory mouse messages and synthetic foreground handles only. No HWND,
# WinForms, OS input, desktop query, catalog, confirmation dialog or launcher.
$ErrorActionPreference = 'Stop'
$path = Join-Path $PSScriptRoot '..\desktop\DesktopShortcuts.cs'
$hash = (Get-FileHash -LiteralPath $path).Hash
if ($hash -ne 'B929800C74E02AAB6062C7293637C5289F06E6E220159575C8F231D38A714728') {
    throw 'Re-review the extracted functions before changing the fixture.'
}
$source = [IO.File]::ReadAllText($path)
function Get-ReviewedSection([string]$First, [string]$After) {
    $start = $source.IndexOf($First,[StringComparison]::Ordinal)
    $end = $source.IndexOf($After,$start,[StringComparison]::Ordinal)
    if ($start -lt 0 -or $end -le $start) {throw 'Source boundaries changed.'}
    $source.Substring($start,$end-$start)
}
$revoke = Get-ReviewedSection 'void StopLooking()' '// The image bytes'
$presentation = Get-ReviewedSection 'internal void Update(' 'static int Style('
$state = Get-ReviewedSection 'bool hot, pressed;' 'protected override bool ShowWithoutActivation'
$messages = Get-ReviewedSection 'internal void CancelPress()' '// The unused corners'
$code = @'
using System;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Collections.Generic;

public sealed class ForegroundCheck {
    static class Environment { public static int TickCount; }
    enum Keys { None, Shift }
    static class SystemInformation { public static readonly Size DragSize=new Size(4,4); }
    struct Message { public int Msg; public IntPtr WParam,Result; }
    class Sink {
        protected virtual void WndProc(ref Message m){}
        protected void Invalidate(){}
    }
    sealed class Screen {
        public readonly Rectangle WorkingArea=new Rectangle(-12000,-12000,24000,24000);
        public readonly string DeviceName="synthetic";
        public static Screen FromHandle(IntPtr h){return new Screen();}
    }
    sealed class Entry {
        public string Title="local",Id="synthetic";
        public Entry Picture {get{return this;}}
        public void Dispose(){}
    }
    sealed class OrbitPlan { public string Status="confirm"; }
    static class OrbitPicker {
        public static bool Ask(Tile t,OrbitPlan p){++t.fixture.prompts;return false;}
    }
    sealed class OrbitHost {
        readonly ForegroundCheck fixture;
        public OrbitHost(ForegroundCheck f){fixture=f;}
        public bool Enabled=true;
        public void Hide(){Enabled=false;}
        public OrbitPlan Review(string sender,string current,string message,bool active) {
            if(!Enabled || !active || current!=sender || message!="orbit."+fixture.session+".synthetic")
                throw new Exception("invalid review target");
            ++fixture.reviews;
            if(fixture.switchInReview)fixture.foreground=(IntPtr)3;
            if(fixture.rotateInReview)++fixture.revision;
            return new OrbitPlan();
        }
        public OrbitPlan Decide(OrbitPlan plan,bool yes,string source,bool valid) {
            if(yes || valid || source!="")throw new Exception("unexpected approval");
            ++fixture.declines;
            return new OrbitPlan{Status="cancelled"};
        }
    }
    sealed class Tile : Sink {
        readonly ForegroundCheck owner;
        public ForegroundCheck fixture {get{return owner;}}
        public Keys ModifierKeys=Keys.None;
        public bool IsHandleCreated=true, Enabled=true, Visible, IsDisposed;
        // Deliberately reuse handle and ID after revocation.
        public IntPtr Handle=(IntPtr)101;
        public Rectangle Bounds,Box;
        public readonly Entry Item;
        @@state@@
        public bool Armed {get{return pressed || permit!=null;}}
        public Tile(ForegroundCheck f,Rectangle box,string title,Entry item) {
            owner=f; Box=Bounds=box; Item=item;hot=false;
        }
        public void Dispose(){Visible=IsHandleCreated=Enabled=false;IsDisposed=true;}
        public void Show(){Visible=true;}
        bool GetCursorPos(out Point p){p=owner.cursor;return true;}
        IntPtr WindowFromPoint(Point p){return owner.WindowFromPoint(p);}
        public void Send(int msg,int keys=0) {
            var m=new Message { Msg=msg,WParam=(IntPtr)keys,Result=IntPtr.Zero };
            WndProc(ref m);
            if(hot)throw new Exception("unexpected visual work");
        }
        @@messages@@
    bool visible, cramped, redraw, clicked, switchInReview, rotateInReview;
    bool Production=true, disposed=false, Asking=false, available=true;
    int lastUpdate,lastClick,page,reviews,prompts,declines;
    long revision;
    float scale;
    string session,origin="synthetic";
    Point cursor;
    Tile looking;
    Rectangle work,actor;
    Func<Rectangle,bool> free;
    OrbitHost host;
    readonly List<Tile> windows=new List<Tile>();
    readonly List<Entry> entries=new List<Entry>();
    void hover(double x,double y){}
    void Clear(){throw new Exception("unexpected failure");}
    void notice(string message){throw new Exception("unexpected notice");}
    bool LoadSelection(){session="synthetic";host.Enabled=true;entries.Add(new Entry());return true;}
    IntPtr foreground;
    static IntPtr GetShellWindow(){return (IntPtr)1;}
    IntPtr GetForegroundWindow(){return foreground;}
    static bool IsWindowVisible(IntPtr h){return h!=IntPtr.Zero && h!=(IntPtr)5;}
    static int GetClassNameW(IntPtr h,StringBuilder b,int n){
        b.Append(h==(IntPtr)2||h==(IntPtr)4||h==(IntPtr)5?"WorkerW":"Other");return b.Length;
    }
    static uint GetWindowThreadProcessId(IntPtr h,out uint pid){pid=h==(IntPtr)4?88u:16u;return 1;}
    IntPtr WindowFromPoint(Point p){return windows.Count==1&&windows[0].Bounds.Contains(p)?windows[0].Handle:IntPtr.Zero;}
    // Production revocation, update, layout, foreground predicates, permit,
    // review and approval guards. Only the fake OrbitPicker can be reached.
    @@body@@
    void Tick(){Update(work,actor,scale,true,r=>available);}
    Tile Start(int x,float dpi,int shell) {
        Environment.TickCount=10000;
        host=new OrbitHost(this);
        foreground=(IntPtr)shell;
        Rectangle area=new Rectangle(x,0,(int)(1600*dpi),(int)(952*dpi));
        Rectangle body=new Rectangle(x+(int)(700*dpi),(int)(120*dpi),(int)(200*dpi),(int)(600*dpi));
        Update(area,body,dpi,true,r=>available);
        Tile t=windows.Single();
        cursor=new Point(t.Box.Left+t.Box.Width/2,t.Box.Top+t.Box.Height/3);
        Look(t,true);
        if(looking!=t || !t.Visible)throw new Exception("shell hover");
        return t;
    }
    void Expect(string scenario,Tile tile,int review,int prompt) {
        if(Asking || tile.Armed || reviews!=review || prompts!=prompt || declines!=review)
            throw new Exception("failed gesture: "+scenario);
    }
    void Revocation(int x,float dpi,int shell,int other) {
        Tile original=Start(x,dpi,shell);
        original.Send(0x201,1);
        var stale=BeginPress(original);
        if(stale==null || !original.Armed)throw new Exception("not armed");
        foreground=(IntPtr)other;
        Tick();
        if(visible||windows.Count!=0||session!=null||looking!=null||!original.IsDisposed||host.Enabled||original.Armed)
            throw new Exception("inert hit region survived foreground loss");
        foreground=(IntPtr)shell;
        Tick();
        Look(original,true);
        original.Send(0x202);
        Press(original,stale);
        Expect("stale tile",original,0,0);
        if(looking!=null)throw new Exception("stale hover revived");
        Tile current=windows.Single();
        Look(current,true);
        if(looking!=current || !current.Visible)throw new Exception("shell return lacks feedback");
        current.Send(0x201,1);
        Environment.TickCount+=30;
        current.Send(0x202);
        Expect("restored",current,1,1);
    }
    void Gesture(int x,float dpi,int shell,int other,string test) {
        Tile t=Start(x,dpi,shell);
        if(test=="foreign-down")foreground=(IntPtr)other;
        if(test=="expired-down")Environment.TickCount+=451;
        if(test=="blocked-down")available=false;
        t.Send(0x201,1);
        bool invalid=test=="foreign-down"||test=="expired-down"||test=="blocked-down";
        if(t.Armed==invalid)throw new Exception("wrong down state: "+test);
        Environment.TickCount+=30;
        foreground=(IntPtr)shell;
        available=true;
        switch(test) {
            case "foreign-up": foreground=(IntPtr)other;break;
            case "different-shell": foreground=(IntPtr)(3-shell);break;
            case "shell-return": foreground=(IntPtr)(3-shell);Tick();foreground=(IntPtr)shell;break;
            case "expired-down": Tick();break;
            case "expired-up": Environment.TickCount+=421;break;
            case "expired-press": Environment.TickCount+=970;Tick();break;
            case "cancel": t.Send(0x1f);break;
            case "capture": t.Send(0x215);break;
            case "leave": t.Send(0x2a3);break;
            case "button-up-move": t.Send(0x200);break;
            case "drag": cursor.Offset(4,0);break;
            case "modifier": t.ModifierKeys=Keys.Shift;break;
            case "blocked-up": available=false;break;
            case "changed-revision": ++revision;break;
            case "changed-session": session="different";break;
            case "changed-host": host=new OrbitHost(this);break;
            case "disabled": host.Enabled=false;break;
            case "redraw": redraw=true;break;
            case "review-focus": switchInReview=true;break;
            case "review-revision": rotateInReview=true;break;
            case "normal-tick": Tick();break;
        }
        t.Send(0x202);
        t.Send(0x202); // Never reuse a consumed permit.
        bool allow=test=="normal"||test=="normal-tick";
        bool reviewed=allow || switchInReview || rotateInReview;
        Expect(test,t,reviewed?1:0,allow?1:0);
    }
    public static string Run() {
        int transitions=0, split=0, positive=0, blocked=0, cancelled=0;
        string[] cases={"normal","normal-tick","expired-down","expired-up","expired-press",
            "different-shell","shell-return","cancel","capture","leave","button-up-move","drag",
            "modifier","blocked-down","blocked-up","changed-revision","changed-session","changed-host",
            "disabled","redraw","review-focus","review-revision"};
        foreach(int x in new[]{-4800,0,3200})
        foreach(float dpi in new[]{1f,1.25f,1.5f,1.75f,2f,2.25f,2.5f,3f})
        foreach(int shell in new[]{1,2}) {
            foreach(int other in new[]{0,3,4,5}) {
                new ForegroundCheck().Revocation(x,dpi,shell,other);++transitions;
                new ForegroundCheck().Gesture(x,dpi,shell,other,"foreign-down");++split;
                new ForegroundCheck().Gesture(x,dpi,shell,other,"foreign-up");++blocked;
            }
            foreach(string test in cases) {
                new ForegroundCheck().Gesture(x,dpi,shell,3,test);
                if(test.StartsWith("normal"))++positive;
                else if(test.StartsWith("review-"))++cancelled;
                else ++blocked;
            }
        }
        if(transitions!=192 || split!=192 || positive!=96 || cancelled!=96 || blocked!=1056)
            throw new Exception("incomplete matrix");
        return "PASS "+(transitions+split+positive+blocked+cancelled)+
            " synthetic cases, 8 DPI scales, 3 origins, Shell and same-process WorkerW.\n"+
            "legacy_foreign_down_prompt_gap=0/"+split+" (30 ms, no intervening refresh).\n"+
            "Revoked and restored="+transitions+"; normal clicks="+positive+
            "; other blocked gestures="+blocked+"; cancelled before prompt during review="+cancelled+".\n"+
            "Every simulated prompt declined. No UI, input, real desktop, catalog or launch.";
    }
}
'@
$code = $code.Replace('@@state@@',$state).Replace('@@messages@@',$messages).Replace('@@body@@',($revoke+$presentation))
if ($PSVersionTable.PSEdition -eq 'Core') {
    Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing.Primitives,System.Collections,System.Linq -CompilerOptions '/langversion:5'
} else {
    Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing,System.Core
}
$result = [ForegroundCheck]::Run()
if ((Get-FileHash -LiteralPath $path).Hash -ne $hash) {throw 'Source changed while testing.'}
$result
"DesktopShortcuts.cs SHA256=$hash"
