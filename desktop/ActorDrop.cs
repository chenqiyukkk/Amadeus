using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace Amadeus
{
    internal enum DropChoice { Cancel, Open, Locate, Admin, Recycle }
    internal enum DropStage { Received, Running, Accepted, Recycled, Cancelled, Failed, Clear, Opening, RequestingAdmin, Locating, OpenAccepted, AdminAccepted, LocateAccepted, OpenUncertain, AdminUncertain, LocateUncertain }

    internal sealed class ActorDrop
    {
        internal readonly string PathName, Identity, Application, AppIdentity, Token;
        readonly int created=Environment.TickCount;
        bool submitted;
        internal bool Fresh { get {return unchecked((uint)(Environment.TickCount-created))<120000u;} }
        internal bool Shortcut { get { return IsShortcut(PathName); } }
        internal static bool IsShortcut(string path) { return !ActorDropShell.IsPackage(path) && Extension(path)==".lnk"; }
        internal bool Packaged { get { return ActorDropShell.IsPackage(PathName); } }
        internal static bool AppVisual(string path) {
            return ActorDropShell.IsPackage(path) || IsShortcut(path) || Extension(path)==".exe";
        }
        internal static DragDropEffects Offer(DragDropEffects allowed)
        {
            if((allowed&DragDropEffects.Copy)!=0)return DragDropEffects.Copy;
            return allowed&DragDropEffects.Link;
        }
        internal static bool SameSelection(string entered,string dropped,int keys,DragDropEffects allowed,bool hit)
        {
            return hit && keys==0 && Offer(allowed)!=DragDropEffects.None &&
                entered!=null && String.Equals(entered,dropped,StringComparison.Ordinal) &&
                (ActorDropShell.IsPackage(entered) || Single(new[]{entered})!=null);
        }
        // Keep this adapter independent of the pending shell operation. A
        // pickup animation receives the enum and one type flag, never a path.
        internal static Action<DropStage> PickupFeedback(bool shortcut,Action<DropStage,bool> notify)
        {
            return stage=>notify(stage,shortcut);
        }
        internal ActorDrop(string path,string id,string app,string appId,string token)
        {
            PathName=path; Identity=id; Application=app; AppIdentity=appId; Token=token;
        }
        static string Extension(string path) { return Path.GetExtension(path).ToLowerInvariant(); }
        internal static bool Released(string entered,string[] dropped,int keys,DragDropEffects allowed,bool hit)
        {
            return SameSelection(entered,Single(dropped),keys,allowed,hit);
        }
        internal static string Single(string[] paths)
        {
            if(paths==null || paths.Length!=1)return null;
            string p=paths[0];
            if(String.IsNullOrEmpty(p)||p.Length<4||p.Length>=260||p[1]!=':'||p[2]!='\\'||
                !(p[0]>='A'&&p[0]<='Z'||p[0]>='a'&&p[0]<='z'))return null;
            foreach(string part in p.Substring(3).Split('\\')) {
                if(part.Length==0||part!=part.Trim()||part.EndsWith(".")||
                    part.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return null;
                foreach(char c in part)if(Char.IsControl(c)||Char.GetUnicodeCategory(c)==
                    System.Globalization.UnicodeCategory.Format)return null;
                string stem=part.Split('.')[0].TrimEnd().ToUpperInvariant();
                if(stem=="CON"||stem=="PRN"||stem=="AUX"||stem=="NUL"||stem=="CONIN$"||stem=="CONOUT$"||
                    (stem.Length==4&&(stem.StartsWith("COM")||stem.StartsWith("LPT"))&&
                    "0123456789¹²³".IndexOf(stem[3])>=0))return null;
            }
            return p;
        }
        internal bool Allows(DropChoice choice)
        {
            if(Packaged)return choice==DropChoice.Open && PathName==Identity && Application==null && Token==null;
            if(Single(new[]{PathName})==null||String.IsNullOrEmpty(Identity))return false;
            if(choice==DropChoice.Locate)return true;
            if(choice==DropChoice.Recycle)return Token==Identity;
            if(choice!=DropChoice.Open&&choice!=DropChoice.Admin)return false;
            if(Shortcut||Extension(PathName)==".exe")
                return Single(new[]{Application})!=null && Extension(Application)==".exe" &&
                    (Shortcut||Application==PathName)&&!String.IsNullOrEmpty(AppIdentity);
            return choice==DropChoice.Open && Array.IndexOf(new[]{".txt",".pdf",".png",".jpg",".jpeg",
                ".webp",".bmp",".gif",".mp3",".wav",".mp4",".mkv",".docx",".xlsx",".pptx",".md"},Extension(PathName))>=0;
        }

        internal static DropStage Feedback(DropChoice choice,DropStage stage)
        {
            if(stage==DropStage.Running)
                return choice==DropChoice.Open?DropStage.Opening:choice==DropChoice.Admin?DropStage.RequestingAdmin:
                    choice==DropChoice.Locate?DropStage.Locating:stage;
            if(stage==DropStage.Accepted)
                return choice==DropChoice.Open?DropStage.OpenAccepted:choice==DropChoice.Admin?DropStage.AdminAccepted:
                    choice==DropChoice.Locate?DropStage.LocateAccepted:stage;
            if(stage==DropStage.Failed)
                return choice==DropChoice.Open?DropStage.OpenUncertain:choice==DropChoice.Admin?DropStage.AdminUncertain:
                    choice==DropChoice.Locate?DropStage.LocateUncertain:stage;
            return stage;
        }

        internal DropStage Run(DropChoice choice,bool confirmed,Func<ActorDrop,DropChoice,bool> execute,
            Action<DropStage> progress)
        {
            if(submitted||!Fresh||!Allows(choice)||(choice==DropChoice.Recycle&&!confirmed))return DropStage.Cancelled;
            // All actions share a single menu grant. Consume it before progress
            // can re-enter this method, even if the shell later cancels.
            submitted=true;
            progress(DropStage.Running);
            try {
                if(execute(this,choice))return choice==DropChoice.Recycle?DropStage.Recycled:DropStage.Accepted;
            } catch(System.ComponentModel.Win32Exception e) {
                if(e.NativeErrorCode==1223)return DropStage.Cancelled;
            } catch(Exception) {}
            return DropStage.Failed;
        }
    }

    internal static partial class ActorDropShell
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Info {
            internal uint Attributes,CreatedLow,CreatedHigh,AccessLow,AccessHigh,WrittenLow,WrittenHigh,
                Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern SafeFileHandle CreateFileW(string name,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
        [DllImport("kernel32.dll")] static extern bool GetFileInformationByHandle(SafeFileHandle h,out Info info);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern uint GetFinalPathNameByHandleW(SafeFileHandle h,StringBuilder path,uint length,uint flags);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern IntPtr ILCreateFromPathW(string path);
        [DllImport("shell32.dll")] static extern void ILFree(IntPtr item);
        [DllImport("shell32.dll")] static extern int SHOpenFolderAndSelectItems(IntPtr item,uint count,IntPtr items,uint flags);

        static string Stamp(string path,bool recycle=false)
        {
            if(ActorDrop.Single(new[]{path})==null||new DriveInfo(path.Substring(0,3)).DriveType!=DriveType.Fixed)return null;
            const uint reject=0x400|0x1000|0x40000|0x400000|0x40;
            for(int i=path.IndexOf('\\',3);i>=0;i=path.IndexOf('\\',i+1))
                if(((uint)File.GetAttributes(path.Substring(0,i))&reject)!=0)return null;
            using(var h=CreateFileW(path,0x80,1,IntPtr.Zero,3,0x300000,IntPtr.Zero)) {
                Info v;
                var name=new StringBuilder(512);
                if(h.IsInvalid||!GetFileInformationByHandle(h,out v)||(v.Attributes&(reject|16))!=0||
                    GetFinalPathNameByHandleW(h,name,512,0)==0||
                    !String.Equals(name.ToString(),@"\\?\"+path,StringComparison.OrdinalIgnoreCase))return null;
                if(recycle&&!Regular(v.Attributes,v.Links,v.IndexHigh|v.IndexLow))return null;
                return Identity(v);
            }
        }

        [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Link {
            [PreserveSig]int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int count,IntPtr data,uint flags);
        }
        // Never invoke a link verb, resolve a missing target or forward arguments.
        static string RawTarget(string path)
        {
            object o=null;
            try {
                o=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
                ((IPersistFile)o).Load(path,0);
                var buf=new StringBuilder(2048);
                return ((Link)o).GetPath(buf,2048,IntPtr.Zero,4)==0?buf.ToString():null;
            } catch(Exception){return null;}
            finally {if(o!=null)Marshal.ReleaseComObject(o);}
        }
        static bool Normal()
        {
            if(!Program.Native||Program.Verify||Program.NativeTest)return false;
            using(var user=WindowsIdentity.GetCurrent())
                return !new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
        }
        // Shell link parsing and the first recycle-bin query may block for
        // seconds. Isolate read-only COM work on one background STA. The
        // form owns consent. No Shell object or execution crosses threads.
        static int inspecting;
        internal static async Task<ActorDrop> PreflightAsync(Func<ActorDrop> inspect,int timeoutMs)
        {
            if(inspect==null||timeoutMs<1||Interlocked.CompareExchange(ref inspecting,1,0)!=0)return null;
            var ready=new TaskCompletionSource<ActorDrop>();
            try {
                var worker=new Thread(delegate() {
                    ActorDrop item=null;
                    try {item=inspect();}catch(Exception){}
                    finally {
                        Interlocked.Exchange(ref inspecting,0);
                        ready.TrySetResult(item);
                    }
                });
                worker.IsBackground=true;
                worker.SetApartmentState(ApartmentState.STA);
                worker.Start();
            } catch(Exception) {
                Interlocked.Exchange(ref inspecting,0);
                return null;
            }
            // A delayed worker may release its objects but cannot display
            // a menu or execute anything after this request has timed out.
            return await Task.WhenAny(ready.Task,Task.Delay(timeoutMs)).ConfigureAwait(false)==ready.Task?
                await ready.Task.ConfigureAwait(false):null;
        }

        internal static ActorDrop Inspect(string path)
        {
            if(!Normal())return null;
            if(IsPackage(path)) {
                string key=RegisteredPackage(path);
                return key==null?null:new ActorDrop(key,key,null,null,null);
            }
            string id=Stamp(path);
            if(id==null)return null;
            bool link=path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase);
            string app=link?RawTarget(path):path, appId=null;
            if(app!=null&&app.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) {
                try {appId=link?Stamp(app):id;}catch(Exception){}
            }
            return new ActorDrop(path,id,appId==null?null:app,appId,
                Transfer(path,id,null)?id:null);
        }

        internal static bool Execute(ActorDrop item,DropChoice choice,Func<bool> live,bool confirmed)
        {
            if(!item.Fresh||!live()||!Normal()||!item.Allows(choice))return false;
            if(item.Packaged)return choice==DropChoice.Open && OpenPackage(item,live);
            if(Stamp(item.PathName)!=item.Identity)return false;
            if(choice==DropChoice.Recycle)
                return confirmed&&item.Fresh&&Transfer(item.PathName,item.Identity,()=>item.Fresh&&live());
            if(choice==DropChoice.Locate) {
                IntPtr pidl=ILCreateFromPathW(item.PathName);
                if(pidl==IntPtr.Zero)return false;
                try {return item.Fresh&&live()&&SHOpenFolderAndSelectItems(pidl,0,IntPtr.Zero,0)==0;}
                finally {ILFree(pidl);}
            }
            if(item.Application!=null&&Stamp(item.Application)!=item.AppIdentity)return false;
            if(!item.Fresh||!live())return false;
            using(var process=Process.Start(new ProcessStartInfo {
                FileName=item.Application??item.PathName,UseShellExecute=true,
                Verb=choice==DropChoice.Admin?"runas":"open",Arguments=""
            }))return process!=null;
        }
    }
}
