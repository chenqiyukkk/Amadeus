using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Amadeus.OrbitV2
{
    // A preview catalog has no targets and no authority. Even a valid gesture
    // would fail catalog lookup. The UI shows only locally synthesized labels.
    internal sealed partial class ShellCatalog
    {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Stock
        {
            internal int Size;
            internal IntPtr Icon;
            internal int Image,Index;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] internal string Path;
        }
        [DllImport("shell32.dll")] static extern int SHGetStockIconInfo(int id,uint flags,ref Stock stock);

        internal static ShellCatalog Fixtures(int count)
        {
            var sample = new ShellCatalog(IntPtr.Zero);
            int[] icons={94,3,31,23,73,77,71,8,17,2,100,105,16,96,40,72,81,1,49,13,95,22};
            string[] names={"此电脑","研究笔记","回收站","帮助","影像资料","安全中心","录音",
                "本地磁盘","网络","示例应用","相机","压缩包","打印机","用户","光盘","照片","密钥",
                "实验记录","工作区","网络位置","笔记本","查找"};
            for (int i=0;i<count;++i)
            {
                int n=i%icons.Length;
                var info=new Stock { Size=Marshal.SizeOf(typeof(Stock)) };
                Bitmap image;
                if (SHGetStockIconInfo(icons[n],0x100,ref info)!=0 || info.Icon==IntPtr.Zero)
                    image=SystemIcons.Application.ToBitmap();
                else
                {
                    try { using(var icon=Icon.FromHandle(info.Icon)) image=icon.ToBitmap(); }
                    finally { DestroyIcon(info.Icon); }
                }
                string label=names[n]+(i>=icons.Length ? " "+(i+1) : "");
                sample.entries.Add(new OrbitEntry((i+1).ToString("x32"),label,image));
            }
            return sample;
        }
    }
}
