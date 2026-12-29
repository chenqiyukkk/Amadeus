// Compile with the exact decoder and catalogue. Mutations are confined to
// a new test directory and copies of the data; the product is read-only.
using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Amadeus.Media;

internal static class VaultCheck {
    static int checks;
    static void Expect(bool value,string label) {
        if(!value)throw new InvalidOperationException(label);
        checks++;
    }
    static void Missing(Action a,string label) {
        try{a();}catch(IOException){checks++;return;}
        throw new InvalidOperationException(label);
    }
    static void Flip(string p,long offset) {
        using(var f=File.Open(p,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {
            f.Position=offset;int b=f.ReadByte();
            if(b<0)throw new InvalidDataException("mutation past end");
            f.Position=offset;f.WriteByte((byte)(b^1));
        }
    }
    static void CannotLoad(string root,string p,long offset,string label) {
        Flip(p,offset);
        try{using(var v=FrameVault.Open(root))Expect(v==null,label);}
        finally{Flip(p,offset);}
    }
    static void CheckPage(FrameVault v,int k) {
        using(var page=v.Page(k)){
            if(page==null||page.Length<12||page.CanWrite)throw new InvalidDataException("page "+k);
            var b=new byte[12];
            if(page.Read(b,0,b.Length)!=12||Encoding.ASCII.GetString(b,0,4)!="RIFF"||
               Encoding.ASCII.GetString(b,8,4)!="WEBP"||BitConverter.ToUInt32(b,4)+8!=page.Length)
                throw new InvalidDataException("header "+k);
        }
    }
    static void Main(string[] args) {
        string source=Path.GetFullPath(args[0]),fixture=Path.GetFullPath(args[1]);
        string root=Path.Combine(fixture,"vault-check-"+Guid.NewGuid().ToString("N"));
        if(!Directory.Exists(fixture)||Directory.Exists(root)||File.Exists(root))throw new ArgumentException("test fixture");
        const string folder=@"avatar\offline-stage\ensemble";
        string painting=Path.Combine(root,folder);
        Directory.CreateDirectory(painting);
        string pack=Path.Combine(painting,"frames.pak"),script=Path.Combine(painting,"player.js");
        string opt=Path.Combine(root,"prefs"),marker=Path.Combine(opt,"motion-v2.txt");
        Expect(FrameVault.Selected(opt),"first run");Directory.CreateDirectory(opt);
        Expect(FrameVault.Selected(opt),"default");
        foreach(string value in new[]{"","legacy","ensemble ","ensemble\n","ENSEMBLE","ensemble"}){
            File.WriteAllText(marker,value,new UTF8Encoding(false));
            Expect(FrameVault.Selected(opt)==(value=="ensemble"),"preference "+value);
        }
        int n=EnsembleCatalog.Pages;
        for(int k=0;k<n;k++)Expect(FrameVault.Index("/cells/"+k+".webp")==k,"url "+k);
        foreach(string bad in new[]{null,"","/cells/.webp","/cells/-1.webp","/cells/00.webp","/cells/1.webp/","/cells/1.webp?","/cells/а.webp","/cells/01.webp","/Cells/1.webp","/cells/"+n+".webp","/cells/888888.webp","/cells/../0.webp"})
            Expect(FrameVault.Index(bad)<0,"rejected route "+bad);
        using(var real=FrameVault.Open(source)){
           Expect(real!=null,"product read");
           Parallel.For(0,n,new ParallelOptions{MaxDegreeOfParallelism=3},k=>CheckPage(real,k));
           using(var js=real.DetachScript())Expect(js.Position==0&&js.Length==EnsembleCatalog.PlayerSize&&!js.CanWrite,"script");
           bool refused=false;try{real.DetachScript();}catch(InvalidOperationException){refused=true;}
           Expect(refused,"single owner");
           Missing(()=>real.Page(-1),"negative");Missing(()=>real.Page(n),"limit");
           real.Dispose();Missing(()=>real.Page(0),"closed");
        }
        try{
            Expect(FrameVault.Open(root)==null,"missing files");
            File.Copy(Path.Combine(source,folder,"player.js"),script);
            Expect(FrameVault.Open(root)==null,"missing archive");
            File.Copy(Path.Combine(source,folder,"frames.pak"),pack);
            CannotLoad(root,script,0,"script bytes");
            CannotLoad(root,pack,0,"header");
            CannotLoad(root,pack,24+36*(n/2)+16,"index");
            long[] offsets=new long[n+1];
            using(var reader=new BinaryReader(File.OpenRead(pack))){
                offsets[0]=24+36*n;
                for(int i=0;i<n;i++){reader.BaseStream.Position=24+36*i;offsets[i+1]=offsets[i]+reader.ReadInt32();}
            }
            var first=new HashSet<int>(EnsembleCatalog.First);
            foreach(int k in first)CannotLoad(root,pack,offsets[k]+9,"first "+k);
            int rest=n-1;while(first.Contains(rest))rest--;
            Expect(rest>0,"separate page");
            Flip(pack,offsets[rest]+12);
            using(var v=FrameVault.Open(root)){
                Expect(v!=null,"load intact first frames");
                Missing(()=>v.Page(rest),"late page");
                CheckPage(v,rest-1);
            }
            Flip(pack,offsets[rest]+12);
            using(var x=FrameVault.Open(root))CheckPage(x,rest);
            using(var trunc=File.Open(pack,FileMode.Open,FileAccess.Write))trunc.SetLength(24+36*n+5);
            Expect(FrameVault.Open(root)==null,"truncated");
        }finally{
            if(File.Exists(pack))File.Delete(pack);
            if(File.Exists(script))File.Delete(script);
            if(File.Exists(marker))File.Delete(marker);
            foreach(var p in new[]{painting,Path.GetDirectoryName(painting),Path.Combine(root,"avatar"),opt,root})
                if(Directory.Exists(p))Directory.Delete(p,false);
        }
        Console.WriteLine("Page reader verified. Parallel SHA-256 and RIFF checks {0}, boot pages {1}, preference, routing and integrity assertions {2}",n,EnsembleCatalog.First.Length,checks);
    }
}
