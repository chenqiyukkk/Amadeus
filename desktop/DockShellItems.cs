using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Amadeus
{
    // Shell metadata is loaded off the UI thread. Never run or resolve a
    // shortcut to discover what an application looks like.
    internal static class DockShellItems
    {
        [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW {
            [PreserveSig]int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int count,IntPtr data,uint flags);
        }
        internal static string Target(string link) {
            if(!link.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))return null;
            object obj=null;
            try {
                obj=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
                ((IPersistFile)obj).Load(link,0);
                var path=new StringBuilder(2048);
                if(((IShellLinkW)obj).GetPath(path,path.Capacity,IntPtr.Zero,4)!=0)return null;
                string exe=Environment.ExpandEnvironmentVariables(path.ToString());
                return DockCatalog.Allowed(exe) && exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?exe:null;
            }catch(Exception){return null;}
            finally {if(obj!=null && Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
        }

        [DllImport("kernel32.dll")]static extern IntPtr OpenProcess(uint access,bool inherit,uint id);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int GetApplicationUserModelId(IntPtr process,ref uint length,StringBuilder id);
        internal static void GroupPackages(IEnumerable<DockTask> tasks) {
            var known=new Dictionary<uint,string>();
            foreach(var task in tasks) {
                if(task.Image!=null && task.Image.IndexOf(@"\WindowsApps\",StringComparison.OrdinalIgnoreCase)<0)continue;
                string id;
                if(!known.TryGetValue(task.Pid,out id)) {
                    IntPtr handle=OpenProcess(0x1000,false,task.Pid);
                    if(handle!=IntPtr.Zero)try {
                        uint length=256;
                        var value=new StringBuilder((int)length);
                        if(GetApplicationUserModelId(handle,ref length,value)==0 &&
                            DockIndex.Package(DockIndex.PackagePrefix+value))id=DockIndex.PackagePrefix+value;
                    }catch(EntryPointNotFoundException){return;}
                    finally{CloseHandle(handle);}
                    known[task.Pid]=id;
                }
                if(id!=null)task.Id=id;
            }
        }

        [ComImport,Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IImageFactory {
            [PreserveSig]int GetImage(Size size,uint flags,out IntPtr bitmap);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid id,out IImageFactory item);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr handle);
        [DllImport("gdi32.dll")]static extern int GetObjectW(IntPtr bitmap,int size,out Pixels p);
        [StructLayout(LayoutKind.Sequential)]
        struct Pixels {internal int type,width,height,stride;internal ushort planes,bpp;internal IntPtr bits;}

        // Prefer the shell's large icon. Copy its premultiplied alpha channel
        // before releasing the HBITMAP (FromHbitmap would lose transparency).
        internal static Bitmap Artwork(string path) {
            if(!DockCatalog.Allowed(path) && !DockIndex.Package(path) && !DockIndex.Special(path))return null;
            var iid=typeof(IImageFactory).GUID;
            IImageFactory item=null;
            IntPtr h=IntPtr.Zero;
            try {
                if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item)!=0 ||
                    item.GetImage(new Size(128,128),5,out h)!=0 || h==IntPtr.Zero)return null;
                Pixels p;
                if(GetObjectW(h,Marshal.SizeOf(typeof(Pixels)),out p)==0||p.bits==IntPtr.Zero||p.bpp!=32||
                    p.width<40||p.height<40||p.width>512||p.height>512||p.width*4!=p.stride)return null;
                var bytes=new byte[p.stride*p.height];
                Marshal.Copy(p.bits,bytes,0,bytes.Length);
                int alpha=0;
                for(int i=3;i<bytes.Length;i+=4)alpha+=bytes[i];
                if(alpha==0)return null;
                var bmp=new Bitmap(p.width,p.height,PixelFormat.Format32bppPArgb);
                var dst=bmp.LockBits(new Rectangle(0,0,p.width,p.height),ImageLockMode.WriteOnly,bmp.PixelFormat);
                try {
                    for(int y=0;y<p.height;y++)
                        Marshal.Copy(bytes,(p.height-y-1)*p.stride,IntPtr.Add(dst.Scan0,y*dst.Stride),p.stride);
                }finally {bmp.UnlockBits(dst);}
                return bmp;
            }catch(Exception){return null;}
            finally {
                if(h!=IntPtr.Zero)DeleteObject(h);
                if(item!=null)Marshal.ReleaseComObject(item);
            }
        }
    }
}
