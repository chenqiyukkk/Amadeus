"""Compile the integrated source list in a disposable private tree. Never run its output."""
from pathlib import Path
import hashlib
import os
import re
import subprocess
import sys
from tempfile import TemporaryDirectory
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE))
from probe import source, PRODUCT

REFS={
    'Microsoft.Web.WebView2.Core.dll':'E6C517412C245C0F0D65FC494D4F7BF883EBA3CFD7023C3F66CC1FE774EC0A22',
    'Microsoft.Web.WebView2.WinForms.dll':'362EDE7ADC427FF631CD313418D6D331C01EB1F7874A5CA54911130739792145',
}


def stage(folder):
    data=source('Amadeus.exe',PRODUCT)
    release=re.findall(rb'(?:[A-F0-9]{64}\r?\n){2}(?:[A-Za-z0-9_.]+\.cs\r?\n)*',data)
    if len(release)!=1:
        raise ValueError()
    names=release[0].decode('ascii').splitlines()[2:]
    if len(names)!=70 or not all(re.fullmatch(r'[a-zA-Z][\w.]*\.cs',s) for s in names):
        raise ValueError()
    actions='Engine Protocol NativeText Catalog Agenda Devices Files Motion Windows'.split()
    orbit=['OrbitCatalog','OrbitHost','OrbitPicker']
    host=['desktop/'+s for s in names]+['desktop-orbit/native/'+n+'.cs' for n in orbit]
    lib=['system-actions/'+n+'.cs' for n in actions]
    seen={}
    for rel in host+lib+['desktop/app.manifest']:
        content=source(rel)
        seen[rel]=content
        dst=folder/rel
        dst.parent.mkdir(parents=True,exist_ok=True)
        dst.write_bytes(content)
    for dll,sha in REFS.items():
        (folder/dll).write_bytes(source('desktop/bin/'+dll,sha,16<<20))
    original=seen['desktop/Organization.cs']
    needle=b'internal sealed class Organization : IDisposable'
    if original.count(needle)!=1:
        raise ValueError()
    (folder/'Organization.g.cs').write_bytes(original.replace(needle,needle.replace(b'class',b'partial class')))
    return ['Organization.g.cs','desktop/SystemRequests.cs','desktop/ShellItems.cs']+lib,host,seen


def compile_units(folder,targets,options):
    base=Path(os.environ['SystemRoot'])
    csc=base/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    env=dict(SystemRoot=str(base),WINDIR=str(base),TEMP=str(folder),TMP=str(folder),USERPROFILE=str(folder))
    args=[csc,'/nologo','/noconfig','/utf8output','/platform:x64','/optimize+','/codepage:65001',
          '/langversion:5','/r:System.dll,System.Core.dll,System.Drawing.dll,System.Web.Extensions.dll',
          '/r:System.Xml.dll,System.Data.dll,System.Xml.Linq.dll,Microsoft.CSharp.dll',*options,
          *[str(folder/t) for t in targets]]
    c=subprocess.run(args,cwd=folder,env=env,capture_output=True,timeout=45,stdin=subprocess.DEVNULL,
                     creationflags=subprocess.CREATE_NO_WINDOW)
    if c.returncode:
        lines=(c.stdout+c.stderr).decode('utf8','replace').splitlines()
        codes=[]
        for line in lines:
            matches=re.search(r'\bCS[0-9]{4}\b',line)
            if matches:
                loc=re.search(r'([A-Za-z0-9_.]+\.cs)\((\d+),\d+\)',line)
                origin=loc[1]+':'+loc[2] if loc and loc[1] in {Path(f).name for f in targets} else 'compiler'
                codes.append(origin+' '+matches[0])
        print('FAIL compile only',codes[:20])
        return False
    return True


def main():
    with TemporaryDirectory(dir=HERE,prefix='compile-') as f:
        folder=Path(f)
        lib,host,seen=stage(folder)
        meta=Path(os.environ['SystemRoot'])/'System32/WinMetadata'
        good=compile_units(folder,lib,['/target:library','/out:Amadeus.Actions.dll',
            '/r:System.Management.dll,System.Runtime.dll,System.Security.dll',
            '/r:'+str(meta/'Windows.Foundation.winmd'),'/r:'+str(meta/'Windows.Media.winmd')])
        if good:
            opts=['/target:winexe','/out:Amadeus.Desktop.exe',
                '/win32manifest:'+str(folder/'desktop/app.manifest'),'/r:Accessibility.dll,System.Windows.Forms.dll,System.Net.Http.dll',
                '/r:LocalActions=Amadeus.Actions.dll',*['/r:'+dll for dll in REFS]]
            good=compile_units(folder,host,opts)
            # Fixed, known production input only. Never execute recordings or
            # write generated output into the product. A mismatch stays a failure.
            extra='desktop/ProductFilm.cs'
            if extra not in host and (HERE.parent/extra).exists():
                seen[extra]=source(extra)
                (folder/extra).write_bytes(seen[extra])
                print('ISSUE ProductFilm.cs present but absent from root release list')
                alt=compile_units(folder,host+[extra],opts)
                print('OBSERVED compile after adding ProductFilm.cs to synthetic list only',alt)
                good=False
        if any(source(r)!=b for r,b in seen.items()):
            raise ValueError()
        batch=hashlib.sha256(b''.join(k.encode()+b'\0'+hashlib.sha256(v).digest() for k,v in sorted(seen.items())))
        print('OBSERVED copied input set SHA256',batch.hexdigest())
        if good:
            print('PASS isolated Actions and desktop compilation, no product code executed')
        return 0 if good else 1


if __name__=='__main__':
    try:
        sys.exit(main())
    except (ValueError,OSError,subprocess.SubprocessError) as exc:
        print('REVIEW compile input or environment',type(exc).__name__)
        sys.exit(2)
