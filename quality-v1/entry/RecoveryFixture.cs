// Deliberately do not import System.IO, System.Threading or System.Diagnostics.
// Use only memory streams and pure path operations, never real files or locks.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Path = System.IO.Path;
using MemoryStream = System.IO.MemoryStream;
using StreamReader = System.IO.StreamReader;
using FileAccess = System.IO.FileAccess;
using FileMode = System.IO.FileMode;
using FileShare = System.IO.FileShare;
using IOException = System.IO.IOException;

namespace Isolation {
    sealed class Problem : Exception {
        internal readonly int Code;
        internal Problem(int code,string unused) { Code=code; }
        internal static Problem Busy() { return new Problem(3,""); }
    }
    sealed class Token : IDisposable {
        internal int Id=120;
        internal int ExitCode=7;
        internal bool WaitForExit(int ms) {
            Project.ms+=ms;
            if (Project.ms>2000) Project.ms=45001;
            return (Project.test=="early" || Project.test=="rollback-busy") && Project.ms>=300;
        }
        internal bool HasExited { get { return Project.test=="exit-at-commit"; } }
        public void Dispose() {}
    }
    static class Locks {
        internal const string Preview="preview",Check="check";
        internal static Token Take(string ignored) { return new Token(); }
        internal static bool Busy() { return false; }
        internal static bool OlderHost() { return Project.test=="rollback-busy" && Project.started; }
        internal static bool Exists(string ignored) {
            return Project.test!="no-preview" && !(Project.test=="lock-lost" && Project.ms>=700);
        }
    }
    static class Process {
        internal static Token Start(string token) {
            Project.started=true;
            if(Project.test=="start-failure")throw new Problem(7,"");
            Project.writeAt=DateTime.UtcNow;
            return new Token();
        }
    }
    sealed class Stopwatch {
        internal static Stopwatch StartNew() {return new Stopwatch();}
        internal long ElapsedMilliseconds {get{return Project.ms;}}
    }
    static class Directory {
        internal static void Move(string a,string b) {Project.Move(a,b);}
        internal static void Delete(string a) {Project.store.Remove(a);}
        internal static string[] GetDirectories(string a,string pattern) {
            return Project.store.Keys.Where(k=>k.StartsWith(@"desktop\.amadeus-") &&
                k.Length==Project.stageKey.Length).ToArray();
        }
    }
    sealed class FileInfo {
        internal long Length;
        internal FileInfo(string x) { Length=Project.store[x].Length; }
    }
    sealed class FileStream : MemoryStream {
        internal readonly string Name;
        internal FileStream(string x) : base(new byte[x.EndsWith("actor-baked.js") ? 16 : 12]) { Name=x; }
    }
    static class File {
        internal static void Move(string a,string b) {Project.Move(a,b);}
        internal static void Delete(string a) {Project.store.Remove(a);}
        internal static DateTime GetLastWriteTimeUtc(string x) {return Project.writeAt;}
        internal static string ReadAllText(string x,Encoding ignored=null) {
            return Project.store.ContainsKey(x)?Project.store[x]:x;
        }
        internal static FileStream OpenRead(string x) {return new FileStream(x);}
        internal static MemoryStream Open(string x,FileMode m,FileAccess a,FileShare s) {
            return new MemoryStream(Encoding.UTF8.GetBytes(Project.Log()));
        }
    }
    sealed class Project {
        internal static string test;
        internal static long ms;
        internal static bool started;
        internal static DateTime writeAt;
        internal static Dictionary<string,string> store=new Dictionary<string,string>();
        internal const string stageKey=@"desktop\.amadeus-00000000000000000000000000000001";
        const string Bin="bin",Host="host",Actions="lib",Report="log",Pending="request";
        const string PendingTx=@"\upgrade.pending",DoneTx=@"\upgrade.committed",
                     BackTx=@"\upgrade.restored",TxMarker=@"\marker";
        static string[] Files=new string[0];
        string[] release={"host","lib","Program.cs"};
        string stage,output,previous,oldId,newId,markerId,journal;
        string requestAtBuild=null;
        Func<bool> canCommit;
        bool saved,installed,recorded,committed,KeepBackup;
        static readonly string One=new string('A',64),Two=new string('B',64),Marker=new string('C',64);
        static readonly string HostId=new string('D',64),LibId=new string('E',64),BundleId=new string('F',64);
        static string Value(string key) {return store.ContainsKey(key)?store[key]:"-";}
        static string At(string x){return x;}
        static bool Exists(string x,bool dir=false){return x==Report||x=="desktop"||store.ContainsKey(x);}
        static string Identity(string x){return Value(x);}
        static string Digest(string x){
#if INTEGRATED
            if(x.EndsWith("bundle.js"))return test=="other-original"?BundleId:OriginalStamp;
#endif
            return x.EndsWith("bundle.js")?BundleId:x.EndsWith(@"\lib")?LibId:Value(x);
        }
        static string RequestId(){return Value(Pending);}
        static string Child(string x,string flags){return "mock";}
        static Problem Mismatch(){return new Problem(5,"");}
        static Problem BackupNotice(){return new Problem(6,"");}
        static Problem UnsafePath(){return new Problem(5,"");}
        static void CheckDirectory(string x) {
            if(test=="foreign-file" && x==Bin)throw BackupNotice();
        }
        static string VerifyBin(string x,bool fresh) {
            if(test=="verify-failure"||test=="restore-failure")throw Mismatch();
            return HostId;
        }
        internal static void Move(string a,string b) {
            if ((test=="install-failure" && a==stageKey+@"\new") ||
                (test=="restore-failure" && a==stageKey+@"\previous") ||
                (test=="marker-failure" && a==Pending)) throw BackupNotice();
            store.Add(b,store[a]); store.Remove(a);
        }
        void Build(Action<int,string> status) {
            stage=stageKey; previous=stage+@"\previous"; output=stage+@"\new";
            store[stage]="stage"; store[output]=Two;
            if(test=="compile-failure")throw BackupNotice();
        }
        void BeginRecord() {
            oldId=Identity(Bin);newId=Identity(output);markerId=Value(Pending);
            string data=String.Join("\n","amadeus-1",stage,oldId,newId,markerId);
            journal=data+"\n"+TextDigest(data);store[stage+PendingTx]=journal;
            recorded=KeepBackup=true;
        }

        // INSERT_REVIEWED_METHODS

        static string R(string layer) {
            return "revealed alpha=255 covered=True service=False animated2D=True preview=False layer="+layer+
                " servicePid=0 foregroundUnchanged=False";
        }
        static string header="mode=native verify=False displays=1 process=120 manager=88";
        static string attach="attached raised=True managedVisible=True target=synthetic alpha=0";
        static string scripts="injected bridge="+TextDigest(@"desktop\bridge.js")+" layout="+TextDigest(@"desktop\NativeLayout.js");
        static string art {
            get {
#if INTEGRATED
                if(test=="other-original")return Art(12,BundleId);
                if(test=="no-baked"||test=="other-baked"||test=="wrong-fallback")return Art(12,OriginalStamp);
                return Art(16,BakedStamp);
#else
                return Art(12,BundleId);
#endif
            }
        }
        static string Art(int bytes,string hash) {
            return "served avatar/kurisu2d/bundle.js bytes="+bytes+" sha256="+hash;
        }
#if INTEGRATED
        const string orbit="v3",otherOrbit="v2",profile="integrated";
#else
        const string orbit="v2",otherOrbit="v3",profile="standalone";
#endif
        static int reads;
        internal static string Log() {
            ++reads;
            DateTime stamp=writeAt;
            if(test=="old")stamp=stamp.AddMinutes(-3);
            if(test=="future")stamp=stamp.AddMinutes(3);
            var lines=new List<string>{header,
                "host=desktop-local build=2026-12-26T15:58:00.0000000Z sha256="+HostId+" chat=NativeChat voice=muted",
                "actions-file sha256="+LibId+" ui=desktop-glass orbit="+orbit,
                "tray=created hotkey=False managerVisible=False",attach,scripts,art,R("55")};
            switch(test) {
                case "wrong-pid":lines[0]=header.Replace("120","1200");break;
                case "verification":lines[0]=header.Replace("False","True");break;
                case "host":lines[1]=lines[1].Replace(HostId,One);break;
                case "actions":lines[2]=lines[2].Replace(LibId,One);break;
                case "bridge":lines[5]=scripts.Replace(TextDigest(@"desktop\bridge.js"),One);break;
                case "layout":lines[5]=scripts.Replace(TextDigest(@"desktop\NativeLayout.js"),One);break;
                case "bundle":lines[6]=art.Substring(0,art.Length-64)+One;break;
                case "length":lines[6]=Regex.Replace(art,"bytes=[0-9]+","bytes=13");break;
                case "wrong-orbit":lines[2]=lines[2].Replace(orbit,otherOrbit);break;
#if INTEGRATED
                case "old-disk-report":lines[2]=lines[2].Replace(orbit,otherOrbit);lines[6]=Art(12,OriginalStamp);break;
#endif
                case "sequence":lines[5]=art;lines[6]=scripts;break;
                case "mixed":lines.Add(header);break;
                case "missing-tray":lines.RemoveAt(3);break;
                case "no-attach":lines.RemoveAt(4);break;
                case "tray-only":lines.RemoveRange(4,4);break;
                case "zero-layer":lines[7]=R("0");break;
                case "preview":lines[7]=R("55").Replace("preview=False","preview=True");break;
                case "zero-alpha":lines[7]=R("55").Replace("alpha=255","alpha=0");break;
                case "budget":lines.Add(new string('X',66000));break;
                case "withdrawn":if(ms>=300)lines.Add("detached synthetic");break;
                case "failed":lines.Add("FAIL startup");break;
                case "shutdown":lines.Add("shutdown");break;
                case "interrupted":lines.Add("recover source=shell");break;
                case "reattach-incomplete":lines.Add(attach);break;
                case "reattach":if(ms>=400)lines.AddRange(new[]{ "recover source=shell",attach,scripts,art,R("66") });break;
                case "race":if(reads>=8)lines.Add("detached synthetic");break;
                case "build-label":lines[1]=lines[1].Replace("2026-12-26T15:58:00.0000000Z","bad-label");break;
                case "foreign-layer":lines.Add("monoMs=80 qa event=frame seq=1 layer=99");break;
                case "overflow-layer":lines[7]=R(new string('9',32));break;
                case "attach-label":lines[4]="attached alpha=0";break;
                case "clock-back":lines.Add("extra");break;
            }
            string prefix=new DateTimeOffset(stamp).ToString("o",CultureInfo.InvariantCulture)+" ";
            string data=String.Join("\n",lines.Select(s=>prefix+s))+"\n";
            if(test=="clock-back")data+=new DateTimeOffset(stamp.AddSeconds(-1)).ToString("o")+" row\n";
            return test=="partial"?data.TrimEnd('\n'):data;
        }
        static int count, failures;
        static void Check(bool ok,string what) {
            count++;
            if(!ok){Console.WriteLine("ISSUE "+what);failures++;}
        }
        static void Start(string name) {
            test=name;ms=0;reads=0;started=false;store.Clear();store[Bin]=One;store[Pending]=Marker;
#if INTEGRATED
            if(name!="no-baked")store[BakedPath]=name=="other-baked"?One:BakedStamp;
#endif
        }
        static void Run(string name,int expected,string active,string backup,string pending,bool retry=false) {
            Start(name);var p=new Project();int actual=0;
            try {
                p.Update((n,s)=>{});
                if(name=="new-request")store[Pending]="new-request";
                p.StartDesktop();
            }catch(Problem e){actual=e.Code;}
            finally{p.Cleanup();}
            Check(actual==expected && Value(Bin)==active && Value(stageKey+@"\previous")==backup &&
                Value(Pending)==pending && (p.KeepBackup==retry) && (Exists(stageKey+PendingTx)==retry) &&
                (expected!=0 || ms>=(name=="reattach"?950:650)),name+" result-"+actual);
            if(retry) {
                test="normal";
                try {
                    var next=new Project();
                    Check(next.Recover() && Value(Bin)==One && Value(Pending)==Marker &&
                          !Exists(stageKey+PendingTx), name+" recovery");
                } catch(Problem){Check(false,name+" recovery error");}
            }
        }
        static void Damage(string name) {
            Start(name);var p=new Project();p.Update((n,s)=>{});
            if(name=="bad-record")store[stageKey+PendingTx]+="X";
            if(name=="bad-backup")store[stageKey+@"\previous"]=Two;
            if(name=="mixed-install")store[Bin]=Marker;
            if(name=="missing-record")store.Remove(stageKey+PendingTx);
            if(name=="bad-marker")store[stageKey+TxMarker]=Two;
            if(name=="two-records") {
                string second=stageKey.Substring(0,stageKey.Length-1)+"2";
                store[second]="stage";store[second+PendingTx]=store[stageKey+PendingTx];
            }
            bool blocked=false;
            try{new Project().Recover();}catch(Problem){blocked=true;}
            Check(blocked && Exists(stageKey+@"\previous") && Exists(Bin),name+" unchanged");
        }
        static int Main() {
            foreach(var n in new[]{"compile-failure","foreign-file","install-failure","marker-failure"})
                Run(n,6,One,"-",Marker);
            Run("verify-failure",5,One,"-",Marker);
            Run("restore-failure",6,"-",One,Marker,true);
            Run("start-failure",7,One,"-",Marker);
            Run("early",7,One,"-",Marker);
            Run("rollback-busy",6,Two,One,Marker,true);
            Run("new-request",6,One,"-","new-request");
            foreach(var n in new[]{"bad-record","bad-backup","mixed-install","missing-record","bad-marker","two-records"})Damage(n);
            foreach(var n in new[]{"wrong-pid","verification","host","actions","bridge","layout","bundle","length","sequence",
                "mixed","missing-tray","no-attach","tray-only","zero-layer","preview","zero-alpha","budget","withdrawn",
                "failed","shutdown","interrupted","reattach-incomplete","partial","clock-back","old","future","no-preview","lock-lost"})
                Run(n,8,Two,One,Marker,true);
            Run("race",6,Two,One,Marker,true);
            Run("exit-at-commit",6,Two,One,Marker,true);
            Run("normal",0,Two,"-","-");
            Run("reattach",0,Two,"-","-");
            Run("wrong-orbit",8,Two,One,Marker,true);
#if INTEGRATED
            Run("no-baked",0,Two,"-","-");
            Run("other-baked",0,Two,"-","-");
            Run("other-original",0,Two,"-","-");
            Run("wrong-fallback",8,Two,One,Marker,true);
            Run("old-disk-report",8,Two,One,Marker,true);
            Start("old-disk-report");store.Remove(Pending);
            var cold=new Project();int result=0;
            try{cold.StartDesktop();}catch(Problem e){result=e.Code;}
            Check(result==8 && ms>=45000 && Value(Bin)==One && !Exists(Pending),"unmodified v2 host timeout");
#endif
            foreach(var n in new[]{"build-label","attach-label","overflow-layer","foreign-layer"}) {
                Start(n);writeAt=DateTime.UtcNow;
                bool accepted=new Project().ReadyLayer(120,HostId,LibId,scripts,art,writeAt)!=null;
                Console.WriteLine("OBSERVED "+profile+" "+n+" parsed="+accepted);
            }
            Console.WriteLine((failures==0?"PASS ":"ISSUE ")+count+" in-memory checks, failures="+failures);
            return failures==0?0:1;
        }
    }
}
