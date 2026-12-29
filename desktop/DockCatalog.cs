using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed class DockCatalog : IDisposable
    {
        static readonly StringComparer ByPath=StringComparer.OrdinalIgnoreCase;
        static readonly string Windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        internal static readonly string Explorer=Path.Combine(Windows,"explorer.exe");
        internal readonly List<DockItem> Items=new List<DockItem>();
        DockIndex index=new DockIndex();
        bool indexing;
        int lastIndex;
        internal int Revision {get;private set;}
        internal int DesktopCount {get;private set;}
        internal List<DockItem> Search(string query,bool desktopOnly) {return index.Search(query,desktopOnly);}
        readonly Dictionary<string,string> aliases=new Dictionary<string,string>(ByPath);
        readonly Dictionary<string,Bitmap> icons=new Dictionary<string,Bitmap>(ByPath);
        readonly Dictionary<string,DockItem> lookup=new Dictionary<string,DockItem>(ByPath);
        readonly List<string> pins=new List<string>(), order=new List<string>();
        readonly HashSet<string> loading=new HashSet<string>(ByPath);
        readonly Control owner;
        readonly Action update;
        readonly string file;
        volatile bool disposed;
        bool pending, scanned;
        internal bool Ready {get{return scanned;}}
        internal DockCatalog(Control owner,Action refreshed,string data) {
            this.owner=owner;update=refreshed;file=Path.Combine(data,"dock-pins.txt");
        }
        internal static bool Allowed(string path) {
            if(String.IsNullOrWhiteSpace(path) || path.Length>2048 || path.Length<5 || !Char.IsLetter(path[0]) ||
                path[1]!=':' || path[2]!='\\' || path.IndexOfAny(Path.GetInvalidPathChars())>=0 ||
                path.IndexOf(':',2)>=0)return false;
            return path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) ||
                   path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase);
        }
        internal static string AppName(string path) {
            if(ByPath.Equals(path,Explorer))return "文件资源管理器";
            if(DockIndex.Package(path))return "应用";
            return Path.GetFileNameWithoutExtension(path);
        }
        internal static bool CanPin(DockItem app) {
            if(app!=null && DockIndex.Package(app.Launch))return true;
            return app!=null && Allowed(app.Launch) &&
                !String.Equals(Path.GetFileName(app.Launch),"ApplicationFrameHost.exe",StringComparison.OrdinalIgnoreCase);
        }
        internal bool Pinned(DockItem a){return a!=null && pins.Contains(a.Id,ByPath);}
        internal void Start() {
            try {
                if(!File.Exists(file))pins.Add(Explorer);
                else foreach(string l in File.ReadLines(file).Take(40))
                    if((Allowed(l)||DockIndex.Package(l)) && !pins.Contains(l,ByPath))pins.Add(l);
            }catch(IOException){}catch(UnauthorizedAccessException){}
            Sync(new List<DockTask>());
            foreach(string pin in pins)MatchShortcut(pin);
            Scan();
            RefreshApps();
        }
        internal void RefreshApps() {
            if(owner==null || disposed || indexing || (scanned && unchecked(Environment.TickCount-lastIndex)<1200))return;
            bool first=!scanned;
            indexing=true;
            Background(delegate {
                var next=new DockIndex();
                try {
                    foreach(var folder in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.CommonDesktopDirectory})
                        next.ReadDesktop(Environment.GetFolderPath(folder));
                    foreach(var folder in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms}) {
                        string path=Environment.GetFolderPath(folder);
                        if(!String.IsNullOrEmpty(path))next.ReadLinks(Links(path,0));
                    }
                    if(first && !disposed) {
                        // Show local launch targets while the shell catalog warms up.
                        next.Finish();
                        var initial=next;
                        next=new DockIndex(initial);
                        Post(delegate {PublishIndex(initial,false);});
                    }
                    if(!disposed)next.ReadShell();
                    next.Finish();
                }finally {
                    Post(delegate {PublishIndex(next,true);});
                }
            });
        }
        internal void PublishIndex(DockIndex next,bool complete) {
            index=next;Revision++;
            DesktopCount=next.Items.Count(a=>a.Desktop);
            if(complete){scanned=true;indexing=false;lastIndex=Environment.TickCount;}
            Sync(last);update();
        }
        // Only accept an object created by this catalog, and a verified Windows
        // app ID, a desktop item with unchanged metadata, or a local exe / link.
        internal bool MayLaunch(DockItem a) {
            if(disposed || a==null || String.IsNullOrEmpty(a.Launch))return false;
            DockEntry record=index.Find(a.Launch);
            DockItem dock;
            bool current=record!=null && ReferenceEquals(record.Item,a);
            if(!current && !(lookup.TryGetValue(a.Id,out dock) && ReferenceEquals(dock,a)))return false;
            if(record!=null && !record.StillCurrent())return false;
            if(DockIndex.Package(a.Launch))return record!=null;
            if(DockIndex.Special(a.Launch))return current;
            if(record!=null && record.Desktop && record.Stamp!=null)return true;
            return Allowed(a.Launch) && File.Exists(a.Launch);
        }
        internal void Launch(DockItem a,Action<string> notify) {
            try {
                if(!MayLaunch(a)){notify("项目已更改或不可用。请重新打开启动台。");return;}
                // Selection is at the trusted native UI edge. Search text, app
                // arguments, alternate verbs and elevated execution are absent.
                using(var p=Process.Start(new ProcessStartInfo(a.Launch){UseShellExecute=true})){}
            }catch(Exception){notify("无法打开所选项目。请检查文件或应用是否可用。");}
        }
        static List<string> Links(string root,int depth) {
            var list=new List<string>();
            try {
                if(depth>6 || (File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)return list;
                list.AddRange(Directory.GetFiles(root,"*.lnk").Take(800));
                foreach(string dir in Directory.GetDirectories(root).Take(400)) {
                    if(list.Count>=1200)break;
                    list.AddRange(Links(dir,depth+1));
                }
            } catch(IOException){}catch(UnauthorizedAccessException){}
            return list;
        }
        void MatchShortcut(string link) {
            if(!link.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)||aliases.ContainsKey(link))return;
            Background(delegate {
                var exe=DockShellItems.Target(link);
                if(exe!=null)Post(delegate {
                    if(!pins.Contains(link,ByPath))return;
                    aliases[link]=exe;
                    Sync(last);update();
                });
            });
        }
        internal void Pin(DockItem item,int at) {
            if(!CanPin(item) || (at>=0 && DockIndex.Package(item.Launch) && index.Find(item.Launch)==null))return;
            pins.RemoveAll(p=>ByPath.Equals(p,item.Id));
            if(at>=0) {
                pins.Insert(Math.Min(at,pins.Count),item.Launch);
                MatchShortcut(item.Launch);
            }
            Save();
            Sync(last);
            update();
        }
        void Save() {
            var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllLines(temp,pins);
                if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
            }catch(IOException){ NativeReport.Write("dock pins=memory-only"); }
             catch(UnauthorizedAccessException){ NativeReport.Write("dock pins=memory-only"); }
        }
        internal int PinnedCount {get{return pins.Count;}}
        List<DockTask> last=new List<DockTask>();
        internal void Scan() {
            if(disposed || pending)return;
            pending=true;
            ThreadPool.QueueUserWorkItem(delegate {
                List<DockTask> next=null;
                try{
                    next=DockWindows.Collect();
                    DockShellItems.GroupPackages(next);
                }catch(Exception){}
                Post(delegate {
                    pending=false;
                    if(next==null)return;
                    if(last.Count==next.Count && next.Select((t,i)=>t.Handle==last[i].Handle &&
                        t.Pid==last[i].Pid && t.Title==last[i].Title && t.Id==last[i].Id).All(b=>b))return;
                    Sync(next);update();
                });
            });
        }
        internal void Sync(List<DockTask> snapshot) {
            last=snapshot;
            var active=new Dictionary<string,List<DockTask>>(ByPath);
            foreach(var t in snapshot) {
                List<DockTask> group;
                if(!active.TryGetValue(t.Id,out group))active[t.Id]=group=new List<DockTask>();
                group.Add(t);
            }
            order.RemoveAll(id=>!active.ContainsKey(id));
            foreach(var t in snapshot)if(!order.Contains(t.Id,ByPath))order.Add(t.Id);
            Items.Clear();
            var seen=new HashSet<string>(ByPath);
            foreach(string id in pins.Concat(order)) {
                if(!seen.Add(id))continue;
                List<DockTask> windows;
                string target;
                if(!active.TryGetValue(id,out windows) && aliases.TryGetValue(id,out target) &&
                    !pins.Contains(target,ByPath) && seen.Add(target))
                    active.TryGetValue(target,out windows);
                DockItem item;
                if(!lookup.TryGetValue(id,out item)) {
                    var first=windows==null?null:windows[0];
                    var path=first==null || pins.Contains(id,ByPath) || DockIndex.Package(id)?id:first.Image;
                    item=new DockItem{Id=id,Name=path==null?(first==null?"应用":first.Title):AppName(path),Launch=path};
                    lookup.Add(id,item);
                }
                var record=index.Find(id);
                if(record!=null)item.Name=record.Item.Name;
                item.Windows.Clear();
                if(windows!=null)item.Windows.AddRange(windows);
                Items.Add(item);
                if(owner!=null)Load(item);
            }
            foreach(var k in lookup.Keys.Where(k=>!Items.Contains(lookup[k])).ToList()) {
                lookup[k].Icon=null;
                lookup.Remove(k);
                // Keep a bounded cache for panels that reference a recently closed window.
                if(icons.Count>128 && icons.ContainsKey(k) && index.Find(k)==null) {
                    Bitmap b=icons[k]; icons.Remove(k);
                    if(b!=null)b.Dispose();
                }
            }
        }
        static void Background(ThreadStart run) {
            var t=new Thread(delegate() {try{run();}catch(Exception){}}){IsBackground=true,Name="Amadeus app catalog"};
            t.SetApartmentState(ApartmentState.STA);t.Start();
        }
        void Post(Action action) {
            try{if(!disposed)owner.BeginInvoke((Action)delegate {if(!disposed)action();});}
            catch(InvalidOperationException){}
        }
        readonly Queue<DockItem> requests=new Queue<DockItem>();
        bool reading;
        internal void Load(DockItem item) {
            if(owner==null || disposed)return;
            Bitmap b;
            if(icons.TryGetValue(item.Id,out b)){item.Icon=b;return;}
            if(!loading.Add(item.Id))return;
            requests.Enqueue(item);
            Next();
        }
        void Next() {
            if(reading||requests.Count==0||disposed)return;
            reading=true;
            var item=requests.Dequeue();
            var first=item.Windows.FirstOrDefault();
            Background(delegate {
                Bitmap icon=null;
                try {icon=DockWindows.LoadIcon(item.Launch,first);}
                finally {
                    if(disposed){if(icon!=null)icon.Dispose();}
                    else Post(delegate {
                        reading=false;loading.Remove(item.Id);
                        icons[item.Id]=item.Icon=icon;
                        DockItem live;
                        if(lookup.TryGetValue(item.Id,out live))live.Icon=icon;
                        var row=index.Find(item.Id);
                        if(row!=null)row.Item.Icon=icon;
                        update();Next();
                    });
                }
            });
        }
        public void Dispose() {
            disposed=true;
            foreach(var b in icons.Values)if(b!=null)b.Dispose();
            icons.Clear();requests.Clear();
        }
    }
}
