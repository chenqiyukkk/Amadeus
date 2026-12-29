using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Amadeus
{
    // Read-only in-process metadata. A query never becomes a path, verb, app ID
    // or command. The launcher can only select items in the current snapshot.
    internal sealed class DockEntry
    {
        internal readonly DockItem Item;
        internal readonly bool Desktop, Folder;
        internal readonly string Stamp;
        internal readonly string Key, Other;
        internal DockEntry(string path,string name,bool desktop,string alias="",string stamp=null,bool folder=false) {
            Item=new DockItem{Id=path,Launch=path,Name=Clean(name)};
            Stamp=stamp;Desktop=desktop;Folder=folder;
            Key=Fold(Item.Name);
            Other=String.Join(" ",alias.Split('|').Select(Fold));
        }
        static string Clean(string name) {
            return Regex.Replace(name,@"[\x00-\x1f\u202a-\u202e\u2066-\u2069]","�");
        }
        internal static string Fold(string s) {
            var key=new StringBuilder(s.Length);
            foreach(char c in s)if(!Char.IsWhiteSpace(c)&&c!='-'&&c!='_'&&c!='.')key.Append(Char.ToUpperInvariant(c));
            return key.ToString();
        }
        internal int Score(string q) {
            if(q.Length==0)return 0;
            if(Key==q)return 0;
            if(Key.StartsWith(q,StringComparison.Ordinal))return 1;
            if(Other.Equals(q)||Other.StartsWith(q+" ",StringComparison.Ordinal)||
                Other.EndsWith(" "+q,StringComparison.Ordinal)||Other.Contains(" "+q+" "))return 2;
            if(Key.Contains(q))return 3;
            return Other.Contains(q)?4:-1;
        }
        internal bool StillCurrent() {
            if(Stamp==null)return true;
            bool f;
            return Stamp==DockIndex.Stamp(Item.Launch,out f) && f==Folder;
        }
    }

    internal sealed class DockIndex
    {
        internal const string PackagePrefix=@"shell:AppsFolder\";
        static readonly Regex PackageName=new Regex(@"^[A-Za-z0-9._-]+_[A-Za-z0-9]+![A-Za-z0-9._-]+\z",
            RegexOptions.CultureInvariant);
        internal static bool Package(string path) {
            return path!=null && path.Length<300 && path.StartsWith(PackagePrefix,StringComparison.Ordinal) &&
                PackageName.IsMatch(path.Substring(PackagePrefix.Length));
        }
        internal static bool Special(string path) {
            Guid g;
            return path!=null && path.StartsWith("shell:::",StringComparison.Ordinal) &&
                Guid.TryParseExact(path.Substring(8),"B",out g);
        }
        internal static string Stamp(string path,out bool folder) {
            folder=false;
            try {
                if(String.IsNullOrEmpty(path)||path.Length<4||!Char.IsLetter(path[0])||
                    path[1]!=':'||path[2]!='\\'||path.IndexOf(':',2)>=0)return null;
                var attributes=File.GetAttributes(path);
                if((attributes & FileAttributes.Hidden)!=0 || String.Equals(Path.GetFileName(path),"desktop.ini",
                    StringComparison.OrdinalIgnoreCase))return null;
                folder=(attributes&FileAttributes.Directory)!=0;
                if(folder)return "D"+Directory.GetCreationTimeUtc(path).Ticks;
                var info=new FileInfo(path);
                return "F"+info.CreationTimeUtc.Ticks+"/"+info.LastWriteTimeUtc.Ticks+"/"+info.Length;
            } catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            return null;
        }
        static readonly StringComparer Ignore=StringComparer.OrdinalIgnoreCase;
        readonly Dictionary<string,DockEntry> byId=new Dictionary<string,DockEntry>(Ignore);
        readonly List<DockEntry> items=new List<DockEntry>();
        internal DockIndex() {}
        internal DockIndex(DockIndex from) {
            foreach(var entry in from.items)Add(entry);
        }
        internal List<DockEntry> Items {get{return items;}}
        internal DockEntry Find(string id) {
            DockEntry entry;return id!=null && byId.TryGetValue(id,out entry)?entry:null;
        }
        void Add(DockEntry entry) {
            if(String.IsNullOrWhiteSpace(entry.Item.Name)||byId.ContainsKey(entry.Item.Id))return;
            byId.Add(entry.Item.Id,entry);items.Add(entry);
        }
        internal List<DockItem> Search(string query,bool desktopOnly) {
            string q=DockEntry.Fold(query);
            var scope=desktopOnly?items.Where(x=>x.Desktop):items.AsEnumerable();
            if(q.Length==0)return scope.Select(x=>x.Item).ToList();
            return scope.Select(x=>new{Row=x,Score=x.Score(q)}).Where(x=>x.Score>=0).
                OrderBy(x=>x.Score).Select(x=>x.Row.Item).ToList();
        }
        internal void ReadDesktop(string root) {
            if(String.IsNullOrEmpty(root) || root.StartsWith(@"\\",StringComparison.Ordinal))return;
            try {
                // Nonrecursive, including folders and documents. Never move, hide,
                // resolve link targets or read document contents to build this list.
                foreach(string path in Directory.EnumerateFileSystemEntries(root)) {
                    bool folder;string stamp=Stamp(path,out folder);
                    if(stamp==null)continue;
                    string file=Path.GetFileName(path);
                    string ext=Path.GetExtension(file);
                    string name=(!folder && (Ignore.Equals(ext,".lnk")||Ignore.Equals(ext,".url")))?
                        Path.GetFileNameWithoutExtension(file):file;
                    Add(new DockEntry(path,name,true,file,stamp,folder));
                }
            }catch(UnauthorizedAccessException){}catch(IOException){}catch(ArgumentException){}
        }
        internal void ReadLinks(IEnumerable<string> links) {
            var existing=new HashSet<string>(items.Where(x=>DockCatalog.Allowed(x.Item.Id) && !x.Folder)
                .Select(x=>x.Item.Name),Ignore);
            foreach(string path in links) {
                if(!DockCatalog.Allowed(path))continue;
                string name=DockCatalog.AppName(path);
                if(existing.Add(name))Add(new DockEntry(path,name,false));
            }
        }
        internal void AddPackage(string id,string title) {
            if(!Package(PackagePrefix+id))return;
            string stem=id.Substring(0,id.LastIndexOf('_',id.IndexOf('!')));
            string aliases=stem+"|"+stem.Substring(stem.LastIndexOf('.')+1);
            switch(stem.ToLowerInvariant()) {
                case "microsoft.windowscalculator":aliases+="|计算器|Calculator|calc|jisuanqi|jsq";break;
                case "microsoft.windowsnotepad":aliases+="|记事本|Notepad";break;
                case "microsoft.windows.photos":aliases+="|照片|Photos";break;
                case "microsoft.screensketch":aliases+="|截图工具|Snipping Tool";break;
                case "microsoft.paint":aliases+="|画图|Paint";break;
                case "microsoft.windowsstore":aliases+="|商店|Microsoft Store";break;
                case "microsoft.windowsterminal":aliases+="|终端|Terminal";break;
                case "microsoft.windowscamera":aliases+="|相机|Camera";break;
            }
            if(Ignore.Equals(title,"ChatGPT"))aliases+="|Chat GPT|聊天机器人";
            Add(new DockEntry(PackagePrefix+id,title,false,aliases));
        }
        void AddSpecial(string id,string title,string aliases="") {
            if(Special("shell:"+id))Add(new DockEntry("shell:"+id,title,true,aliases));
        }
        internal void ReadShell() {
            AddSpecial("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}","此电脑","我的电脑|This PC|Computer|文件资源管理器|Explorer");
            AddSpecial("::{645FF040-5081-101B-9F08-00AA002F954E}","回收站","Recycle Bin|Trash");
            AddSpecial("::{26EE0668-A00A-44D7-9371-BEB064C98683}","控制面板","Control Panel");
            AddSpecial("::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}","网络","Network");
            object shell=null;
            try {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                ReadFolder(shell,"shell:AppsFolder",true);
                ReadFolder(shell,0,false);
            }catch(Exception){ }
            finally {Release(shell);}
        }
        static void Release(object value) {
            if(value!=null && Marshal.IsComObject(value))Marshal.ReleaseComObject(value);
        }
        static object Get(object target,string name,params object[] args) {
            return target.GetType().InvokeMember(name,BindingFlags.GetProperty|BindingFlags.InvokeMethod,null,target,args);
        }
        void ReadFolder(object shell,object name,bool packages) {
            object folder=null,list=null;
            try {
                folder=Get(shell,"NameSpace",name);
                list=Get(folder,"Items");
                int count=Convert.ToInt32(Get(list,"Count"));
                for(int i=0;i<count;i++) {
                    object row=null;
                    try {
                        row=Get(list,"Item",i);
                        string id=Get(row,"Path") as string;
                        if(String.IsNullOrEmpty(id) || (packages?!Package(PackagePrefix+id):!Special("shell:"+id)))continue;
                        string title=Get(row,"Name") as string;
                        if(String.IsNullOrWhiteSpace(title))continue;
                        if(packages)AddPackage(id,title);else AddSpecial(id,title);
                    }catch(Exception){}
                    finally{Release(row);}
                }
            }catch(Exception){}
            finally{Release(list);Release(folder);}
        }
        internal void Finish() {
            items.Sort((x,y)=>StringComparer.CurrentCultureIgnoreCase.Compare(x.Item.Name,y.Item.Name));
        }
    }
}
