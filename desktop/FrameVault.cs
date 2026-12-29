using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Amadeus.Media
{
    // Shared by the launcher and the desktop. Both must choose exactly the
    // same pinned script. An archive is index data and WebP bytes only.
    internal sealed class FrameVault : IDisposable
    {
        const string DirectoryName=@"avatar\offline-stage\ensemble";
        const string Stem="/cells/";
        FileStream pack,script;
        readonly object gate=new object();
        byte[] header;
        long[] starts;
        internal static bool Selected(string folder) {
            try {
                if(!Directory.Exists(folder))return true;
                if(Redirected(folder))return false;
                string marker=Path.Combine(folder,"motion-v2.txt");
                if(!File.Exists(marker))return true;
                return !Redirected(marker)&&new FileInfo(marker).Length==8&&File.ReadAllText(marker)=="ensemble";
            } catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        }
        static bool Redirected(string path) {
            return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;
        }
        static string FixedPath(string root,string file) {
            string value=Path.Combine(root,DirectoryName,file);
            for(string p=value;!String.Equals(p,root,StringComparison.OrdinalIgnoreCase);p=Path.GetDirectoryName(p))
                if(p==null||Redirected(p))throw new IOException("Unexpected actor path");
            return value;
        }
        static string Hex(byte[] bytes) {
            return BitConverter.ToString(bytes).Replace("-","");
        }
        static byte[] Read(FileStream f,int count) {
            var b=new byte[count];
            int i=0;
            while(i<count) {
                int n=f.Read(b,i,count-i);
                if(n<=0)throw new EndOfStreamException();
                i+=n;
            }
            return b;
        }
        static void Check(bool ok) {
            if(!ok)throw new IOException("Unexpected actor pack");
        }
        void Load(string root) {
            script=File.OpenRead(FixedPath(root,"player.js"));
            Check(script.Length==EnsembleCatalog.PlayerSize);
            using(var h=SHA256.Create())Check(Hex(h.ComputeHash(script))==EnsembleCatalog.ScriptHash);
            script.Position=0;
            pack=new FileStream(FixedPath(root,"frames.pak"),FileMode.Open,FileAccess.Read,FileShare.Read,32768,FileOptions.RandomAccess);
            Check(pack.Length==EnsembleCatalog.ArchiveSize);
            int count=EnsembleCatalog.Pages;
            header=Read(pack,24+36*count);
            using(var h=SHA256.Create())Check(Hex(h.ComputeHash(header))==EnsembleCatalog.IndexHash);
            Check(Encoding.ASCII.GetString(header,0,8)=="AMD2WebP"&&BitConverter.ToInt32(header,8)==2&&
                BitConverter.ToInt32(header,12)==count&&BitConverter.ToInt64(header,16)==pack.Length);
            starts=new long[count+1];
            starts[0]=header.Length;
            for(int i=0;i<count;i++){
                int n=BitConverter.ToInt32(header,24+i*36);
                Check(n>0&&n<=16777216);
                starts[i+1]=starts[i]+n;
            }
            Check(starts[count]==pack.Length);
            // A corrupt first painting selects the previous actor before the
            // WebView opens. Other pages are authenticated at first use.
            foreach(int index in EnsembleCatalog.First)using(var page=Page(index))Check(page.Length>0);
        }
        internal static FrameVault Open(string root) {
            FrameVault trial=new FrameVault();
            try {
                trial.Load(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar));
                var result=trial;trial=null;return result;
            } catch(IOException){return null;}
              catch(UnauthorizedAccessException){return null;}
              catch(CryptographicException){return null;}
            finally{if(trial!=null)trial.Dispose();}
        }
        internal FileStream DetachScript(){
            if(script==null)throw new InvalidOperationException("Already transferred");
            var result=script;script=null;return result;
        }
        // Parse exactly the virtual URL fragment, never a filesystem path.
        internal static int Index(string name) {
            if(name==null||!name.StartsWith(Stem,StringComparison.Ordinal)||!name.EndsWith(".webp",StringComparison.Ordinal))
                return -1;
            int digits=name.Length-Stem.Length-5;
            if(digits<1||digits>5||digits>1&&name[Stem.Length]=='0')return -1;
            int n=0;
            for(int j=0;j<digits;j++) {
                int v=name[Stem.Length+j]-'0';
                if(v<0||v>9)return -1;
                n=n*10+v;
            }
            return n<EnsembleCatalog.Pages?n:-1;
        }
        internal Stream Page(int i){
            Check(i>=0&&i<EnsembleCatalog.Pages);
            byte[] b;
            lock(gate) {
                if(pack==null)throw new IOException("Actor pack closed");
                pack.Position=starts[i];
                b=Read(pack,(int)(starts[i+1]-starts[i]));
            }
            byte[] bytes;
            using(var h=SHA256.Create())bytes=h.ComputeHash(b);
            for(int k=0;k<bytes.Length;k++)Check(bytes[k]==header[28+i*36+k]);
            return new MemoryStream(b,false);
        }
        public void Dispose() {
            lock(gate){
                if(pack!=null){pack.Dispose();pack=null;}
                if(script!=null){script.Dispose();script=null;}
            }
        }
    }
}
