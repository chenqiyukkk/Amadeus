using System;
using System.ComponentModel;
using System.Windows.Forms;
using System.Linq;
using System.Runtime.InteropServices;
namespace Amadeus {
    internal static class DropChecks {
        static int count;
        static void Check(bool value,[System.Runtime.CompilerServices.CallerLineNumber] int line=0) {
            if(!value) {
                Console.Error.WriteLine("Failed case {0} at Checks.cs:{1}",count+1,line);
                throw new Exception("Failed case "+(count+1));
            }
            count++;
        }
        static void CheckInspection() {
            var caller=System.Threading.Thread.CurrentThread.ManagedThreadId;
            var fixture=new ActorDrop(@"C:\Demo\notes.txt","fixture",null,null,"fixture");
            using(var began=new System.Threading.ManualResetEvent(false))
            using(var release=new System.Threading.ManualResetEvent(false)) {
                int worker=caller,performed=0;
                var apartment=System.Threading.ApartmentState.Unknown;
                var pending=ActorDropShell.PreflightAsync(delegate {
                    worker=System.Threading.Thread.CurrentThread.ManagedThreadId;
                    apartment=System.Threading.Thread.CurrentThread.GetApartmentState();
                    began.Set();
                    return release.WaitOne(1400)?fixture:null;
                },3200);
                Check(began.WaitOne(1000));
                try {
                    Check(!pending.IsCompleted&&worker!=caller&&apartment==System.Threading.ApartmentState.STA);
                    var next=ActorDropShell.PreflightAsync(delegate {performed++;return fixture;},250);
                    Check(next.Wait(700)&&next.Result==null&&performed==0);
                } finally {release.Set();}
                Check(pending.Wait(2000)&&object.ReferenceEquals(pending.Result,fixture));
            }
            var error=ActorDropShell.PreflightAsync(delegate {throw new System.IO.IOException("sample");},500);
            Check(error.Wait(1500)&&error.Result==null);
            using(var slow=new System.Threading.ManualResetEvent(false))
            using(var done=new System.Threading.ManualResetEvent(false)) {
                var stale=ActorDropShell.PreflightAsync(delegate {
                    slow.WaitOne(1600);done.Set();return fixture;
                },75);
                try {Check(stale.Wait(1450)&&stale.Result==null);}
                finally {slow.Set();}
                Check(done.WaitOne(1000));
                ActorDrop refreshed=null;
                for(int i=0;i<100&&refreshed==null;i++) {
                    System.Threading.Thread.Sleep(10);
                    refreshed=ActorDropShell.PreflightAsync(()=>fixture,600).Result;
                }
                Check(object.ReferenceEquals(refreshed,fixture)&&stale.Result==null);
            }
        }
        static void Main() {
            Console.WriteLine(NativeInvite.Verify());
            CheckInspection();
            const string file=@"C:\Demo\报告 & 资料.pdf",app=@"D:\Demo\App.exe",link=@"D:\Demo\App.lnk";
            foreach(string s in new string[]{null,"",@".\file",@"\\share\file",@"\\?\C:\x",@"C:\x:stream",
                @"C:\..\x",@"C:\aux.txt",@"C:\COM1",@"C:\bad. ",@"C:\bad.\x",@"C:\file*","C:\\evil\u202etxt.exe",
                "shell:AppsFolder","https://example.invalid","C:\\x.exe\" /arg"})
                Check(ActorDrop.Single(new[]{s})==null);
            Check(ActorDrop.Single(null)==null&&ActorDrop.Single(new[]{file,app})==null);
            Check(ActorDrop.Single(new[]{file})==file);
            string tag=Guid.NewGuid().ToString("N");
            var test=@"C:\Fixtures\DropTest-"+tag+@"\Amadeus-QA-Direct.exe";
            Check(NativeInvite.TestSelection(test,tag));
            Check(NativeInvite.TestSelection(test.Replace("Direct.exe","File.txt"),tag));
            Check(NativeInvite.TestSelection(test.Replace("Direct.exe","App.lnk"),tag));
            Check(!NativeInvite.TestSelection(test,Guid.NewGuid().ToString("N")));
            Check(!NativeInvite.TestSelection(test,null));
            Check(!NativeInvite.TestSelection(test.Replace("Direct.exe","Other.exe"),tag));
            Check(!NativeInvite.TestSelection(test.Replace("DropTest-","Backup-"),tag));
            Check(!NativeInvite.TestSelection(null,tag));
            Check(ActorDrop.Offer(DragDropEffects.Move|DragDropEffects.Link)==DragDropEffects.Link);
            Check(ActorDrop.Offer(DragDropEffects.Link|DragDropEffects.Copy)==DragDropEffects.Copy);
            Check(ActorDrop.AppVisual(app)&&ActorDrop.AppVisual(link)&&!ActorDrop.AppVisual(file));
            var fileData=new DataObject();
            fileData.SetData(DataFormats.FileDrop,false,new[]{app});
            Check(ActorDropShell.ReadSelection(fileData)==app);
            fileData.SetData(DataFormats.FileDrop,false,new[]{app,link});
            Check(ActorDropShell.ReadSelection(fileData)==null);
            Check(ActorDropShell.ReadSelection(new DataObject(DataFormats.UnicodeText,app))==null);
            var pkg=ActorDropShell.Apps+"Acme.Demo_abcdefghijklm!Entry";
            Check(ActorDrop.SameSelection(pkg,pkg,0,DragDropEffects.Link,true));
            Check(!ActorDrop.SameSelection(pkg,pkg+"2",0,DragDropEffects.Link,true));
            Check(ActorDrop.AppVisual(pkg));
            var registration=new ActorDrop(pkg,pkg,null,null,null);
            Check(registration.Allows(DropChoice.Open) && !registration.Allows(DropChoice.Admin));
            Check(!registration.Allows(DropChoice.Locate)&&!registration.Allows(DropChoice.Recycle));
            Check(!new ActorDrop(pkg,pkg+"2",null,null,null).Allows(DropChoice.Open));
            foreach(string suffix in new[]{" -x","/f","\r\n","..\\test","\u202e","@x","|other",";","?x","\""})
                Check(!ActorDrop.SameSelection(pkg+suffix,pkg+suffix,0,DragDropEffects.Link,true));
            Check(!ActorDropShell.IsPackage(ActorDropShell.Apps+"Acme.Demo!Entry"));
            Check(!ActorDropShell.IsPackage(ActorDropShell.Apps+"anything"));
            Check(!ActorDrop.SameSelection("shell:Downloads","shell:Downloads",0,DragDropEffects.Copy,true));
            Check(ActorDrop.Released(file,new[]{file},0,DragDropEffects.All,true));
            Check(ActorDrop.Released(app,new[]{app},0,DragDropEffects.Link,true));
            Check(ActorDrop.Released(link,new[]{link},0,DragDropEffects.Move|DragDropEffects.Link,true));
            Check(!ActorDrop.Released(link,new[]{link},0,DragDropEffects.Move,true));
            Check(!ActorDrop.Released(app,new[]{file},0,DragDropEffects.Link,true));
            Check(!ActorDrop.Released(file,new[]{file},0,DragDropEffects.Move,true));
            Check(!ActorDrop.Released(file,new[]{app},0,DragDropEffects.Copy,true));
            Check(!ActorDrop.Released(file,new[]{file,app},0,DragDropEffects.Copy,true));
            Check(!ActorDrop.Released(file,new[]{file},0,DragDropEffects.Copy,false));
            foreach(int key in new[]{1,2,4,8,16,32})
                Check(!ActorDrop.Released(file,new[]{file},key,DragDropEffects.Copy,true));
            var doc=new ActorDrop(file,"id",null,null,null);
            var exe=new ActorDrop(app,"id",app,"id",null);
            var lnk=new ActorDrop(link,"id",app,"id","id");
            var broken=new ActorDrop(link,"id",null,null,null);
            Check(lnk.Shortcut && broken.Shortcut && !doc.Shortcut && !exe.Shortcut);
            Check(ActorDrop.IsShortcut(@"D:\Demo\UPPER.LNK") && !ActorDrop.IsShortcut(@"D:\demo.lnk.pdf"));
            var seen=DropStage.Clear;
            bool shown=false;
            Action<DropStage,bool> sink=(state,shortcut)=>{seen=state;shown=shortcut;};
            var linkFeedback=ActorDrop.PickupFeedback(lnk.Shortcut,sink);
            var docFeedback=ActorDrop.PickupFeedback(doc.Shortcut,sink);
            foreach(DropStage state in Enum.GetValues(typeof(DropStage))){
                linkFeedback(state);Check(seen==state && shown);
                docFeedback(state);Check(seen==state && !shown);
            }
            Check(!new ActorDrop(link,"id",app,"id",null).Allows(DropChoice.Recycle));
            Check(doc.Allows(DropChoice.Open)&&!doc.Allows(DropChoice.Admin)&&!doc.Allows(DropChoice.Recycle));
            Check(exe.Allows(DropChoice.Admin)&&!exe.Allows(DropChoice.Recycle));
            Check(lnk.Allows(DropChoice.Open)&&lnk.Allows(DropChoice.Admin));
            Check(broken.Allows(DropChoice.Locate)&&!broken.Allows(DropChoice.Open)&&!broken.Allows(DropChoice.Recycle));
            foreach(var ext in new[]{"cmd","bat","ps1","js","url","hta","reg","vbs","scr","msc","msi"}) {
                var blocked=new ActorDrop(@"C:\test."+ext,"id",null,null,null);
                Check(!blocked.Allows(DropChoice.Open)&&!blocked.Allows(DropChoice.Admin));
            }
            int calls=0,running=0;
            Func<ActorDrop,DropChoice,bool> fake=(i,c)=>{calls++;return true;};
            Action<DropStage> phase=s=>{Check(s==DropStage.Running);running++;};
            Check(lnk.Run(DropChoice.Cancel,true,fake,phase)==DropStage.Cancelled);
            Check(lnk.Run(DropChoice.Recycle,false,fake,phase)==DropStage.Cancelled);
            Check(doc.Run(DropChoice.Admin,true,fake,phase)==DropStage.Cancelled);
            Check(exe.Run(DropChoice.Recycle,true,fake,phase)==DropStage.Cancelled);
            Check(lnk.Run((DropChoice)100,true,fake,phase)==DropStage.Cancelled);
            Check(calls==0&&running==0);
            Check(lnk.Run(DropChoice.Recycle,true,fake,phase)==DropStage.Recycled&&calls==1);
            Check(doc.Run(DropChoice.Open,false,fake,phase)==DropStage.Accepted);
            Check(broken.Run(DropChoice.Locate,false,fake,phase)==DropStage.Accepted);
            Check(exe.Run(DropChoice.Admin,false,(i,c)=>{throw new Win32Exception(1223);},phase)==DropStage.Cancelled);
            Check(lnk.Run(DropChoice.Recycle,true,fake,phase)==DropStage.Cancelled);
            var plain=new ActorDrop(file,"id",null,null,"id");
            Check(plain.Run(DropChoice.Recycle,true,(i,c)=>false,phase)==DropStage.Failed);
            Check(new ActorDrop(file,"id",null,null,null).Run(DropChoice.Open,false,
                (i,c)=>{throw new Exception();},phase)==DropStage.Failed);
            Check(calls==3&&running==6);
            var choices=new[]{DropChoice.Open,DropChoice.Admin,DropChoice.Locate};
            // A delayed or repeated menu callback must never dispatch twice,
            // including when Windows rejected a previous elevation request.
            Check(exe.Run(DropChoice.Admin,false,fake,phase)==DropStage.Cancelled);
            foreach(var request in choices){
                var past=new ActorDrop(app,"id",app,"id","id");
                var stamp=typeof(ActorDrop).GetField("created",
                    System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                stamp.SetValue(past,unchecked(Environment.TickCount-120001));
                Check(!past.Fresh&&past.Run(request,false,fake,phase)==DropStage.Cancelled);
                var fresh=new ActorDrop(app,"id",app,"id","id");
                int n=calls;
                Check(fresh.Run(request,false,fake,s=>{
                    Check(fresh.Run(request,false,fake,phase)==DropStage.Cancelled);
                })==DropStage.Accepted);
                Check(fresh.Run(DropChoice.Recycle,true,fake,phase)==DropStage.Cancelled);
                Check(calls==n+1);
            }
            Check(calls==6&&running==6);
            var pending=new[]{DropStage.Opening,DropStage.RequestingAdmin,DropStage.Locating};
            var accepted=new[]{DropStage.OpenAccepted,DropStage.AdminAccepted,DropStage.LocateAccepted};
            var uncertain=new[]{DropStage.OpenUncertain,DropStage.AdminUncertain,DropStage.LocateUncertain};
            for(int i=0;i<choices.Length;i++){
                Check(ActorDrop.Feedback(choices[i],DropStage.Running)==pending[i]);
                Check(ActorDrop.Feedback(choices[i],DropStage.Accepted)==accepted[i]);
                Check(ActorDrop.Feedback(choices[i],DropStage.Failed)==uncertain[i]);
                Check(ActorDrop.Feedback(choices[i],DropStage.Cancelled)==DropStage.Cancelled);
            }
            Check(ActorDrop.Feedback(DropChoice.Recycle,DropStage.Recycled)==DropStage.Recycled);
            Check(!new ActorDrop(file,"id",null,null,"changed").Allows(DropChoice.Recycle));
            Check(new ActorDrop(file,"id",null,null,"id").Run(DropChoice.Recycle,true,
                (i,c)=>i.PathName==file&&c==DropChoice.Recycle,phase)==DropStage.Recycled);
            Check(new ActorDrop(link,"id",app,"a","id").Run(DropChoice.Recycle,true,
                (i,c)=>i.PathName==link&&i.PathName!=i.Application,phase)==DropStage.Recycled);
            var iface=typeof(ActorDropShell.ITransferSource);
            Check(iface.GUID==new Guid("00adb003-bde9-45c6-8e29-d09f9353e108"));
            var methods=iface.GetMethods().OrderBy(m=>m.MetadataToken).ToArray();
            Check(String.Join(",",methods.Select(m=>m.Name))=="Advise,Unadvise,SetProperties,OpenItem,MoveItem,RecycleItem");
            var shell=typeof(ActorDropShell.IShellItem);
            Check(shell.GUID==new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"));
            Check(String.Join(",",shell.GetMethods().OrderBy(m=>m.MetadataToken).Select(m=>m.Name))==
                "BindToHandler,GetParent,GetDisplayName,GetAttributes,Compare");
            Check(methods[5].GetParameters().Select(p=>p.ParameterType).SequenceEqual(
                new[]{shell,shell,typeof(uint),shell.MakeByRefType()}));
            Check(methods[5].ReturnType==typeof(int)&&methods[5].GetParameters()[3].IsOut);
            Check(Marshal.SizeOf(typeof(ActorDropShell.BinInfo))==24);
            foreach(uint attr in new uint[]{1,2,4,16,64,0x400,0x1000,0x4000,0x40000,0x400000})
                Check(!ActorDropShell.Regular(attr,1,123));
            Check(ActorDropShell.Regular(32,1,123)&&!ActorDropShell.Regular(32,2,123)&&!ActorDropShell.Regular(32,1,0));
            const string root=@"C:\",sid="S-1-5-21-123",dest=@"C:\$Recycle.Bin\S-1-5-21-123\$RTEST.pdf";
            foreach(int hr in new[]{1,-1,0x270001,0x270004,0x270005,0x27000b,0x270010,unchecked((int)0x800704c7)})
                Check(!ActorDropShell.Receipt(hr,true,true,root,sid,dest,dest,true));
            Check(ActorDropShell.Receipt(0,true,true,root,sid,dest,null,true));
            Check(ActorDropShell.Receipt(0,true,false,root,sid,dest,dest,true));
            Check(!ActorDropShell.Receipt(0,false,true,root,sid,dest,dest,true));
            Check(!ActorDropShell.Receipt(0,true,false,root,sid,dest,file,true));
            Check(!ActorDropShell.Receipt(0,true,true,root,sid,dest,dest,false));
            Check(!ActorDropShell.Receipt(0,true,true,root,sid,file,file,true));
            Check(!ActorDropShell.Receipt(0,true,true,root,"other",dest,dest,true));
            Console.WriteLine("PASS "+count+" synthetic checks, fake executor only");
        }
    }
}
