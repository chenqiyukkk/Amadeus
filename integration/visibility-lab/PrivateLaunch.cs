using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.ComponentModel;
using System.Threading;

// Launch only the purpose-built probe, never the installed desktop process.
// No desktop switch, global input hook or access to another app's surfaces.
namespace Amadeus {
    public static class PrivateLaunch {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Startup {
            public int size;
            public string reserved,desktop,title;
            public int x,y,w,h,columns,rows,fill,flags;
            public short show,bytes;
            public IntPtr data,input,output,error;
        }
        [StructLayout(LayoutKind.Sequential)]struct Child {public IntPtr process,thread;public uint pid,tid;}
        [DllImport("user32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
        static extern IntPtr CreateDesktopW(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr security);
        [DllImport("user32.dll",SetLastError=true)]static extern bool CloseDesktop(IntPtr desk);
        [DllImport("user32.dll",SetLastError=true)]static extern bool SetThreadDesktop(IntPtr desk);
        [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint tid);
        [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
        static extern bool CreateProcessW(string app,StringBuilder cmd,IntPtr processInfo,IntPtr threadInfo,bool inherit,
            uint flags,IntPtr env,string work,ref Startup startup,out Child child);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(IntPtr h,uint millis);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetExitCodeProcess(IntPtr h,out uint status);
        public static int Run(string stage,string output) {
            var parent=new DirectoryInfo(Path.GetFullPath(stage));
            var lab=new DirectoryInfo(Path.GetFullPath(output));
            Guid id;
            if(!parent.Name.StartsWith("build-") || !Guid.TryParseExact(parent.Name.Substring(6),"N",out id) ||
                parent.Parent==null || parent.Parent.Name!="desktop" || lab.Name!="visibility-lab" ||
                lab.Parent==null || lab.Parent.Name!="integration" || parent.Parent.Parent.FullName!=lab.Parent.Parent.FullName)
                throw new InvalidOperationException("Wrong test directory");
            string app=Path.Combine(parent.FullName,"Amadeus.GlassProbe.exe");
            foreach(var name in new[]{app,parent.FullName,parent.Parent.FullName,lab.FullName,lab.Parent.FullName})
                if((File.GetAttributes(name)&FileAttributes.ReparsePoint)!=0)throw new IOException("Redirected input");
            Exception failure=null;
            int code=-1;
            var worker=new Thread(delegate() {
                try {
                    var original=GetThreadDesktop(GetCurrentThreadId());
                    string name="AmadeusGlass_"+Guid.NewGuid().ToString("N");
                    var desk=CreateDesktopW(name,IntPtr.Zero,IntPtr.Zero,0,0xc7,IntPtr.Zero);
                    if(desk==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
                    try {
                        var startup=new Startup{size=Marshal.SizeOf(typeof(Startup)),desktop=name};
                        Child child;
                        if(!CreateProcessW(app,new StringBuilder("\""+app+"\" --verify-glass"),
                           IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,lab.FullName,ref startup,out child))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        CloseHandle(child.thread);
                        try {
                            if(WaitForSingleObject(child.process,55000)!=0)throw new TimeoutException();
                            uint value;
                            if(!GetExitCodeProcess(child.process,out value))throw new Win32Exception(Marshal.GetLastWin32Error());
                            code=unchecked((int)value);
                        } finally {CloseHandle(child.process);}
                    } finally {
                        if(original!=IntPtr.Zero && GetThreadDesktop(GetCurrentThreadId())==desk)SetThreadDesktop(original);
                        CloseDesktop(desk);
                    }
                } catch(Exception ex){failure=ex;}
            });
            worker.Start();worker.Join();
            if(failure!=null)throw failure;
            return code;
        }
    }
}
