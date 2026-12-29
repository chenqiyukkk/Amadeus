"""Run a paced, CPU-only replay. No real desktop process is read or started."""
from pathlib import Path
import os, subprocess, sys, tempfile, datetime
sys.path.insert(0,str(Path(__file__).resolve().parent))
from probe import HERE, source
PINS={'DriftLayout.cs':'C053D534F09F38D6FCC120BEBC7EAD6B4E94AFAAAED87D6F9F02131E0825B986',
      'DriftMotion.cs':'625A6834ADD527F7EE6639BE729F14766D8E8FBACED540FA7CE6ACA8BAD07ACD'}
def run(tmp,secs):
    windows=os.environ['SystemRoot']
    opts=dict(cwd=tmp,env=dict(SystemRoot=windows,WINDIR=windows,TEMP=str(tmp),TMP=str(tmp),USERPROFILE=str(tmp)),
              stdin=subprocess.DEVNULL,creationflags=subprocess.CREATE_NO_WINDOW,capture_output=True)
    for name,sha in PINS.items():
        code=source('desktop-orbit/orbit-v3/'+name,sha)
        if b'DllImport' in code or b'System.IO' in code: raise ValueError()
        (tmp/name).write_bytes(code)
    csc=Path(windows)/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    subprocess.run([csc,'/nologo','/noconfig','/optimize+','/r:System.dll,System.Core.dll,System.Drawing.dll',
                    '/target:exe','/platform:x64','/out:Soak.exe',HERE/'Soak.cs',*PINS],timeout=20,check=True,**opts)
    print(datetime.datetime.now().astimezone().isoformat(), 'synthetic-only 32ms, Tide, 200%, 14 items, no renderer')
    for name,sha in PINS.items(): print(name,sha)
    result=subprocess.run([tmp/'Soak.exe',str(secs)],timeout=secs+20,**opts)
    print(result.stdout.decode('ascii','replace').replace('\r\n','\n'),end='')
    return result.returncode if result.returncode in (0,1) else 2
if __name__=='__main__':
    try:
        with tempfile.TemporaryDirectory(dir=HERE,prefix='soak-') as t:
            sys.exit(run(Path(t),120 if '--long' in sys.argv else 10))
    except (OSError,ValueError,subprocess.SubprocessError):
        print('REVIEW pinned motion dependencies or compiler')
        sys.exit(2)
