"""Compile a separate entry point and exercise hidden native settings. No desktop launch."""
from pathlib import Path
import os,subprocess,tempfile,zipfile,hashlib
here=Path(__file__).resolve().parent
work=here.parents[1]
root=Path(os.environ.get("AMADEUS_PREFS_SOURCE",work))
src=root/'desktop'
csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
common=[csc,'/nologo','/langversion:5','/codepage:65001','/platform:x64','/optimize+','/r:System.Drawing.dll','/r:System.Web.Extensions.dll']
with tempfile.TemporaryDirectory() as directory:
    d=Path(directory)
    env=dict(os.environ,TEMP=directory,TMP=directory)
    def run(*args):
        result=subprocess.run(args,cwd=d,env=env,capture_output=True,timeout=60,creationflags=subprocess.CREATE_NO_WINDOW)
        for output in (result.stdout,result.stderr):
            if output:print(output.decode('utf-8',errors='replace'),flush=True)
        result.check_returncode()
    pkg=src/'.cache/WebView2.1.0.3537.50.nupkg'
    assert hashlib.sha256(pkg.read_bytes()).hexdigest().upper()=='5EA526BBD728ADDA0DA4D31219267E96460494A427E4894C4E09D9F320F4B9AA'
    refs=['Microsoft.Web.WebView2.'+name+'.dll' for name in ('Core','WinForms')]
    with zipfile.ZipFile(pkg) as z:
        for ref in refs:(d/ref).write_bytes(z.read('lib/net462/'+ref))
    meta=Path(os.environ['WINDIR'])/'System32/WinMetadata'
    (d/'Organization.g.cs').write_text((src/'Organization.cs').read_text(encoding='utf-8-sig').replace('internal sealed class Organization : IDisposable','internal sealed partial class Organization : IDisposable'),encoding='utf-8')
    run(*common,'/target:library','/out:Actions.dll','/r:System.Management.dll','/r:System.Runtime.dll','/r:System.Security.dll',*('/r:'+str(meta/('Windows.'+n+'.winmd')) for n in ('Foundation','Media')),'Organization.g.cs',src/'SystemRequests.cs',src/'ShellItems.cs',*(root/'system-actions'/(n+'.cs') for n in 'Engine Protocol NativeText Catalog Agenda Devices Files Motion Windows'.split()))
    sources={f.name:f for f in src.glob('*.cs')}
    sources.update({f.name:f for f in (work/'desktop').glob('*.cs')})
    if 'FrameVault.cs' in sources and 'EnsembleCatalog.cs' not in sources:
        catalog='avatar/offline-stage/ensemble/EnsembleCatalog.cs'
        sources['EnsembleCatalog.cs']=work/catalog if (work/catalog).is_file() else root/catalog
    run(*common,'/target:exe','/main:Amadeus.VoicePreferenceLayout','/out:Layout.exe','/r:Accessibility.dll','/r:System.Windows.Forms.dll','/r:System.Net.Http.dll','/r:LocalActions=Actions.dll',*('/r:'+ref for ref in refs),*sources.values(),*(root/'desktop-orbit/native'/('Orbit'+n+'.cs') for n in ('Catalog','Host','Picker')),here/'Layout.cs')
    run(d/'Layout.exe')
