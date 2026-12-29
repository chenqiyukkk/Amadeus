"""Real-time timer regression, about six minutes.

Uses the unmodified desktop pipe and private worker, a temporary virtualenv and
two in-memory synthetic replies. No GPU, voice model, network, sound or desktop.
"""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import venv

ROOT=Path(__file__).resolve().parents[2]
CACHE = r"""
from pathlib import Path
import os
def read_fixed(text,locale):
    if (text,locale)==("こんにちは。","ja-JP"):
        Path("cache.pid").write_text(str(os.getpid()))
        return b"\x01\x00"*4800
"""
MODEL = r"""
from pathlib import Path
import os,time
class GsvEngine:
    def __init__(self):
        Path("loader.pid").write_text(str(os.getpid()))
    def synthesize(self,text,locale):
        if (text,locale)!=("你好。","zh-CN"):raise ValueError()
        if Path("block").exists():
            Path("inference.pid").write_text(str(os.getpid()))
            time.sleep(120)
        return b"\x02\x00"*4800
"""
CS=r"""
using System;
using System.Diagnostics;
using System.Threading;
using System.IO;
namespace Amadeus {
    static class Program {
        internal static string Root=Directory.GetCurrentDirectory();
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        static int Pid(string path){return Int32.Parse(File.ReadAllText(path+".pid"));}
        static void Expire(GsvPipe pipe,int pid,int expected){
            var elapsed=Stopwatch.StartNew();
            using(var child=Process.GetProcessById(pid)){
                Check(child.WaitForExit(expected+15000),"child did not retire");
                Check(elapsed.ElapsedMilliseconds>=expected-3000,"child stopped early");
            }
            Check(pipe.ModelLabel=="按需加载","stale model indicator after retirement");
            Console.WriteLine("PASS real idle deadline {0} ms, observed {1} ms",expected,elapsed.ElapsedMilliseconds);
        }
        static int Main(){try{return Run();}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
        static int Run(){
            var none=CancellationToken.None;
            using(var pipe=new GsvPipe()){
                Check(pipe.Next("こんにちは。","ja-JP",none).GetAwaiter().GetResult().DurationMs==100,"cached reply");
                Check(!File.Exists("loader.pid"),"fixed phrase loaded a model");
                Expire(pipe,Pid("cache"),45000);
                pipe.Warm(true);
                Check(SpinWait.SpinUntil(()=>pipe.ModelLabel=="模型就绪",12000),"warm-up failed");
                int id=Pid("loader");
                Check(pipe.Next("你好。","zh-CN",none,true).GetAwaiter().GetResult().DurationMs==100,"dynamic reply");
                Check(pipe.Next("こんにちは。","ja-JP",none).GetAwaiter().GetResult().DurationMs==100,"second fixed line");
                Check(id==Pid("cache"),"warm and fixed line did not share their worker");
                Expire(pipe,id,300000);
                File.WriteAllText("block","1");
                using(var request=new CancellationTokenSource()) {
                    var inference=pipe.Next("你好。","zh-CN",request.Token,true);
                    Check(SpinWait.SpinUntil(()=>File.Exists("inference.pid") &&
                        new FileInfo("inference.pid").Length>0,12000),"no synthesis");
                    using(var worker=Process.GetProcessById(Pid("inference"))){
                        var elapsed=Stopwatch.StartNew();
                        request.Cancel();
                        bool cancelled=false;
                        try { inference.GetAwaiter().GetResult(); }
                        catch(OperationCanceledException){cancelled=true;}
                        Check(cancelled && worker.WaitForExit(4000),"active request was not cancelled");
                        Console.WriteLine("PASS cancelled blocked inference in {0} ms",elapsed.ElapsedMilliseconds);
                    }
                }
                Check(pipe.Next("こんにちは。","ja-JP",none).GetAwaiter().GetResult().DurationMs==100,"no cache recovery");
                using(var worker=Process.GetProcessById(Pid("cache"))){
                    pipe.Reset();
                    Check(worker.WaitForExit(4000),"reset leaked a process");
                }
                Console.WriteLine("PASS recovery after cancellation and reset");
            }
            return 0;
        }
    }
}
"""


def test():
    with tempfile.TemporaryDirectory() as work:
        fixture=Path(work)
        venv.EnvBuilder(with_pip=False).create(fixture/"vibevoice_env")
        conv=fixture/"conversation"
        conv.mkdir()
        shutil.copyfile(ROOT/"conversation/gsv_worker.py",conv/"gsv_worker.py")
        (conv/"gsv_cache.py").write_text(CACHE,encoding="utf-8")
        (conv/"gsv_engine.py").write_text(MODEL,encoding="utf-8")
        (fixture/"Idle.cs").write_text(CS,encoding="utf-8-sig")
        compiler=Path(os.environ["WINDIR"])/"Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        env=dict(os.environ,USERPROFILE=work,TEMP=work,TMP=work)
        subprocess.run([compiler,"/nologo","/langversion:5","/platform:x64","/codepage:65001",
                        "/r:System.Web.Extensions.dll","/out:Idle.exe","Idle.cs",
                        ROOT/"desktop/JapaneseSource.cs",ROOT/"desktop/GsvPipe.cs"],
                       cwd=work,env=env,check=True,timeout=45,creationflags=subprocess.CREATE_NO_WINDOW)
        result=subprocess.run([fixture/"Idle.exe"],cwd=work,env=env,timeout=440,capture_output=True,
                              creationflags=subprocess.CREATE_NO_WINDOW)
        for stream in (result.stdout,result.stderr):
            if stream:print(stream.decode("utf-8",errors="replace"),flush=True)
        result.check_returncode()
        if result.stdout.count(b"PASS ") != 4:
            raise RuntimeError("missing worker retirement measurements")


if __name__=="__main__":
    test()
