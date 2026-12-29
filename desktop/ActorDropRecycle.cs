using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Amadeus
{
    internal static partial class ActorDropShell
    {
        // Windows SDK 10.0.26100.0, ShObjIdl_core.h. Keep every preceding slot.
        // Import only through RecycleItem. No general deletion interface.
        [ComImport,Guid("00ADB003-BDE9-45C6-8E29-D09F9353E108"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface ITransferSource {
            [PreserveSig]int Advise(IntPtr sink,out uint cookie);
            [PreserveSig]int Unadvise(uint cookie);
            [PreserveSig]int SetProperties(IntPtr props);
            [PreserveSig]int OpenItem(IShellItem item,uint flags,ref Guid iid,out IntPtr obj);
            [PreserveSig]int MoveItem(IShellItem item,IShellItem dest,[MarshalAs(UnmanagedType.LPWStr)]string name,
                uint flags,out IShellItem result);
            [PreserveSig]int RecycleItem(IShellItem source,IShellItem bin,uint flags,out IShellItem result);
        }
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IShellItem {
            [PreserveSig]int BindToHandler(IntPtr context,ref Guid handler,ref Guid iid,out ITransferSource transfer);
            [PreserveSig]int GetParent(out IShellItem parent);
            [PreserveSig]int GetDisplayName(uint kind,out IntPtr name);
            [PreserveSig]int GetAttributes(uint mask,out uint attributes);
            [PreserveSig]int Compare(IShellItem other,uint hint,out int order);
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct BinInfo { internal uint Size; internal long Bytes,Count; }
        [DllImport("shell32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
        static extern int SHQueryRecycleBinW(string root,ref BinInfo info);
        [DllImport("shell32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IShellItem item);
        [DllImport("shell32.dll",ExactSpelling=true)]
        static extern int SHGetKnownFolderItem(ref Guid id,uint flags,IntPtr token,ref Guid iid,out IShellItem item);

        static string Identity(Info v)
        {
            return String.Join("/",new uint[]{v.Volume,v.IndexHigh,v.IndexLow,v.CreatedHigh,v.CreatedLow,
                v.WrittenHigh,v.WrittenLow,v.SizeHigh,v.SizeLow,v.Attributes,v.Links});
        }
        internal static bool Regular(uint attributes,uint links,uint index)
        {
            // Read-only, hidden, system, directory, device, reparse, offline, encrypted or recall.
            const uint excluded=1|2|4|16|64|0x400|0x1000|0x4000|0x40000|0x400000;
            return links==1&&index!=0&&(attributes&excluded)==0;
        }
        static string FilePath(IShellItem item)
        {
            IntPtr name=IntPtr.Zero;
            try {
                return item!=null&&item.GetDisplayName(0x80058000,out name)==0?
                    Marshal.PtrToStringUni(name):null;
            } finally {if(name!=IntPtr.Zero)Marshal.FreeCoTaskMem(name);}
        }
        static void Release(object obj)
        {
            try {if(obj!=null)Marshal.ReleaseComObject(obj);}catch(Exception){}
        }
        static bool SameBin(IShellItem receipt,IShellItem bin)
        {
            IShellItem parent=null;
            try {
                int order;
                return receipt.GetParent(out parent)==0&&parent!=null&&
                    parent.Compare(bin,0x10000000,out order)==0&&order==0;
            } finally {Release(parent);}
        }
        internal static bool Receipt(int hr,bool returned,bool sameBin,string root,string sid,
            string heldPath,string returnedPath,bool sameFile)
        {
            if(hr!=0||!returned||!sameFile||String.IsNullOrEmpty(sid)||String.IsNullOrEmpty(heldPath))return false;
            string prefix=root+@"$Recycle.Bin\"+sid+@"\";
            return heldPath.StartsWith(prefix+"$R",StringComparison.OrdinalIgnoreCase)&&
                heldPath.IndexOf('\\',prefix.Length)<0&&
                (sameBin||String.Equals(heldPath,returnedPath,StringComparison.OrdinalIgnoreCase));
        }
        static bool CheckReceipt(int hr,IShellItem result,IShellItem bin,string root,string sid,
            SafeFileHandle held,Info original)
        {
            if(hr!=0||result==null)return false;
            var name=new StringBuilder(1024);
            uint n=GetFinalPathNameByHandleW(held,name,1024,0);
            if(n<5||n>=1024||!name.ToString().StartsWith(@"\\?\",StringComparison.Ordinal))return false;
            string now=name.ToString().Substring(4);
            bool canonical=SameBin(result,bin);
            if(!Receipt(hr,true,canonical,root,sid,now,canonical?null:FilePath(result),true))return false;
            // A still-open handle alone is not evidence of an accessible recycled object.
            using(var dest=CreateFileW(now,0x80,7,IntPtr.Zero,3,0x300000,IntPtr.Zero)) {
                Info current;
                return !dest.IsInvalid&&GetFileInformationByHandle(dest,out current)&&
                    current.Volume==original.Volume&&current.IndexHigh==original.IndexHigh&&
                    current.IndexLow==original.IndexLow&&current.Links==1;
            }
        }

        // null authorization means preflight only. Acquire all objects afresh after confirmation.
        static bool Transfer(string path,string id,Func<bool> authorized)
        {
            IShellItem source=null,parent=null,bin=null,result=null;
            ITransferSource handler=null;
            var folders=new List<SafeFileHandle>();
            try {
                if(IntPtr.Size!=8||Thread.CurrentThread.GetApartmentState()!=ApartmentState.STA||
                    !Normal()||String.IsNullOrEmpty(id)||Stamp(path,true)!=id)return false;
                var root=Path.GetPathRoot(path);
                var drive=new DriveInfo(root);
                if(drive.DriveFormat!="NTFS"||path.StartsWith(root+@"$Recycle.Bin\",StringComparison.OrdinalIgnoreCase))
                    return false;
                string sid;
                using(var user=WindowsIdentity.GetCurrent())sid=user.User.Value;
                for(int i=path.IndexOf('\\',3);i>=0;i=path.IndexOf('\\',i+1)) {
                    var folder=CreateFileW(path.Substring(0,i),0x80,3,IntPtr.Zero,3,0x2300000,IntPtr.Zero);
                    folders.Add(folder);
                    Info v;
                    if(folder.IsInvalid||!GetFileInformationByHandle(folder,out v)||
                        (v.Attributes&(0x400|0x1000|0x40000|0x400000|16))!=16)return false;
                }
                var stats=new BinInfo{Size=(uint)Marshal.SizeOf(typeof(BinInfo))};
                Guid shell=typeof(IShellItem).GUID,transfer=typeof(ITransferSource).GUID;
                Guid recycle=new Guid("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC");
                Guid bhid=new Guid("D5E346A1-F753-4932-B403-4574800E2498");
                if(SHQueryRecycleBinW(root,ref stats)!=0||
                    SHGetKnownFolderItem(ref recycle,0,IntPtr.Zero,ref shell,out bin)!=0||bin==null||
                    SHCreateItemFromParsingName(path,IntPtr.Zero,ref shell,out source)!=0||
                    FilePath(source)!=path||source.GetParent(out parent)!=0||parent==null||
                    FilePath(parent)!=Path.GetDirectoryName(path)||
                    parent.BindToHandler(IntPtr.Zero,ref bhid,ref transfer,out handler)!=0||handler==null)
                    return false;
                if(authorized==null)return true;
                // Keep a handle to the original file through the move, allow rename, deny writes.
                using(var held=CreateFileW(path,0x80,5,IntPtr.Zero,3,0x300000,IntPtr.Zero)) {
                    Info original;
                    if(held.IsInvalid||!GetFileInformationByHandle(held,out original)||Identity(original)!=id||
                        FilePath(source)!=path||Stamp(path,true)!=id||!authorized())return false;
                    const uint TSF_NORMAL=0;
                    int hr=handler.RecycleItem(source,bin,TSF_NORMAL,out result);
                    return CheckReceipt(hr,result,bin,root,sid,held,original);
                }
            } catch(Exception){return false;}
            finally {
                Release(result);Release(handler);Release(parent);Release(source);Release(bin);
                foreach(var folder in folders)folder.Dispose();
            }
        }
    }
}
