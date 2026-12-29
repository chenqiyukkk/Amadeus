using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using OleData = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace Amadeus
{
    internal static partial class ActorDropShell
    {
        // Explorer can offer a shell selection with no CF_HDROP. Ask the
        // Windows shell to resolve the selection. Do not deserialize a
        // custom managed clipboard format or accept paths from text/URLs.
        const string ShellSelection = "Shell IDList Array";
        const string FolderGuid = @"::{4234d49b-0245-4df3-b780-3893943456e1}\";
        internal const string Apps = @"shell:AppsFolder\";
        static readonly Regex PackageSyntax = new Regex(
            @"\A[A-Za-z0-9][A-Za-z0-9._-]*_[A-Za-z0-9]+![A-Za-z0-9][A-Za-z0-9._-]*\z",
            RegexOptions.CultureInvariant);

        internal static bool IsPackage(string key)
        {
            return key!=null && key.Length<300 && key.StartsWith(Apps,StringComparison.Ordinal) &&
                PackageSyntax.IsMatch(key.Substring(Apps.Length));
        }

        internal static string PackageKey(string parsingName)
        {
            if(parsingName==null || parsingName.Length>350)return null;
            string key=null;
            foreach(var root in new[]{Apps,FolderGuid,"shell:"+FolderGuid})
                if(parsingName.StartsWith(root,StringComparison.OrdinalIgnoreCase)) {
                    key=Apps+parsingName.Substring(root.Length);
                    break;
                }
            return IsPackage(key)?key:null;
        }

        // ShObjIdl_core.h: preceding slots are necessary for GetCount/GetItemAt.
        [ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISelection
        {
            [PreserveSig]int BindToHandler(IntPtr context,ref Guid handler,ref Guid iid,out IntPtr result);
            [PreserveSig]int GetPropertyStore(uint flags,ref Guid iid,out IntPtr result);
            [PreserveSig]int GetPropertyDescriptionList(IntPtr key,ref Guid iid,out IntPtr result);
            [PreserveSig]int GetAttributes(uint flags,uint mask,out uint attributes);
            [PreserveSig]int GetCount(out uint count);
            [PreserveSig]int GetItemAt(uint index,out IShellItem item);
        }
        [DllImport("shell32.dll",ExactSpelling=true)]
        static extern int SHCreateShellItemArrayFromDataObject([MarshalAs(UnmanagedType.Interface)]OleData data,
            ref Guid iid,out ISelection selection);

        static string ShellName(IShellItem item,uint kind)
        {
            IntPtr name=IntPtr.Zero;
            try {
                if(item==null || item.GetDisplayName(kind,out name)!=0 || name==IntPtr.Zero)return null;
                return Marshal.PtrToStringUni(name);
            } finally { if(name!=IntPtr.Zero)Marshal.FreeCoTaskMem(name); }
        }
        static string ApplicationSelection(IShellItem item)
        {
            IShellItem parent=null;
            try {
                if(item.GetParent(out parent)!=0 || parent==null ||
                    !String.Equals(ShellName(parent,0x80028000),FolderGuid.TrimEnd('\\'),
                                   StringComparison.OrdinalIgnoreCase))return null;
                string name=ShellName(item,0x80028000);
                // AppsFolder can return just the AUMID even for an absolute
                // parsing request. Accept it only after checking the parent.
                return PackageKey(name) ?? PackageKey(Apps+name);
            } finally { if(parent!=null)Marshal.ReleaseComObject(parent); }
        }

        internal static string ReadSelection(System.Windows.Forms.IDataObject data)
        {
            if(data==null)return null;
            ISelection items=null;
            IShellItem item=null;
            try {
                // Never downgrade a rejected multi-select to one shell item.
                if(data.GetDataPresent(DataFormats.FileDrop,false))
                    return ActorDrop.Single(data.GetData(DataFormats.FileDrop,false) as string[]);
                var ole=data as OleData;
                if(ole==null || !data.GetDataPresent(ShellSelection,false))return null;
                Guid iid=typeof(ISelection).GUID;
                uint count;
                if(SHCreateShellItemArrayFromDataObject(ole,ref iid,out items)!=0 || items==null ||
                   items.GetCount(out count)!=0 || count!=1 || items.GetItemAt(0,out item)!=0 || item==null)
                    return null;
                string file=ShellName(item,0x80058000); // SIGDN_FILESYSPATH
                if(!String.IsNullOrEmpty(file))return ActorDrop.Single(new[]{file});
                return ApplicationSelection(item);
            } catch(Exception) {
                return null;
            } finally {
                if(item!=null)Marshal.ReleaseComObject(item);
                if(items!=null)Marshal.ReleaseComObject(items);
            }
        }

        // A package does not own an executable or a shortcut we can recycle.
        // Resolve its registered identifier both for the prompt and at commit.
        static string RegisteredPackage(string key)
        {
            if(!IsPackage(key))return null;
            IShellItem item=null;
            try {
                Guid iid=typeof(IShellItem).GUID;
                if(SHCreateItemFromParsingName(key,IntPtr.Zero,ref iid,out item)!=0 || item==null)return null;
                var name=ApplicationSelection(item);
                return name==key ? key : null;
            } finally { if(item!=null)Marshal.ReleaseComObject(item); }
        }

        [ComImport,Guid("2e941141-7f97-4756-ba1d-9decde894a3d"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IApplicationActivationManager
        {
            [PreserveSig]int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)]string id,
                [MarshalAs(UnmanagedType.LPWStr)]string arguments,uint options,out uint processId);
        }
        static bool OpenPackage(ActorDrop item,Func<bool> live)
        {
            string name=RegisteredPackage(item.PathName);
            if(name==null || name!=item.Identity)return false;
            object manager=null;
            try {
                manager=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("45ba127d-10a8-46ea-8ab7-56ea9078943c")));
                uint pid;
                return item.Fresh && live() &&
                    ((IApplicationActivationManager)manager).ActivateApplication(name.Substring(Apps.Length),null,0,out pid)==0;
            } finally { if(manager!=null)Marshal.ReleaseComObject(manager); }
        }
    }
}
