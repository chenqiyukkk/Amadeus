"""No native entry points. Separate pure production decisions and future prototype."""
from pathlib import Path
from tempfile import TemporaryDirectory
import subprocess,sys,os
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parent))
from probe import source
PINS={
    'orbit-v2/WallpaperLease.cs':'32A321FB54754761F486B2C3DD34997F6A87A43F084C0D15BE551B73629E7741',
    'orbit-v2/OrbitLayout.cs':'6C6ECB3D44D04506F37AA5D8E4D0F4DE94C6038B64979B72B206822C7256E841',
    'orbit-v2-next/MonitorPlan.cs':'6AEEEC237E4489E032A6FFED97D6A3877E8AB41C28E7FD438E1161E9742732F6',
    'orbit-v2-next/DualSession.cs':'D917E3E260C60F979A818E7DD976B71893776F70E344617ABA14AD2B32E6A6E0'}
CURRENT={
    'desktop/OrbitV2.g.cs':'029BE611060A95B8BAD2CAF3081DF8EF0E3DF754FFB84D947775CEB51B73F885',
    'desktop-orbit/orbit-v3/HostCover.cs':'464C0B9E646290A7003DBB087ABF09E018A68D6EF2DDBD5D61B57E60EC8C18E0',
    'desktop-orbit/orbit-v3/DriftGuard.cs':'DB65DC0D1A794DAD1EFBFFC657F4D8096B73FDBBA38F8FF7CB7B114E806E6E7C'}
def run(folder):
    names=[]
    legacy='--legacy' in sys.argv
    print('ARCHIVE upstream V2 + V2-next only' if legacy else 'Generated V2 lease + V3 HostCover/DriftGuard')
    for part,sha in (PINS if legacy else CURRENT).items():
        raw=source(('desktop-orbit/' if legacy else '')+part,sha)
        if part.endswith('HostCover.cs'):
            raw=raw.rsplit(b'namespace Amadeus.OrbitV3',1)[0]
        if part.endswith('OrbitV2.g.cs'):
            raw=raw.split(b'// Source: desktop-orbit/orbit-v2/WallpaperLease.cs')[1]
        if part.endswith(('/WallpaperLease.cs','OrbitV2.g.cs')):
            raw,sep,_=raw.partition(b'[DllImport(')
            if not sep:
                raise ValueError()
            raw+=b'}\n}\n'
        if any(key in raw for key in (b'DllImport',b'System.IO',b'System.Diagnostics',b'System.Windows.Forms',b'System.Net')):
            raise ValueError()
        names.append(Path(part).name)
        (folder/names[-1]).write_bytes(raw)
    base=os.environ['SystemRoot']
    env=dict(SystemRoot=base,WINDIR=base,USERPROFILE=str(folder),TMP=str(folder),TEMP=str(folder))
    csc=Path(base)/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    opts=dict(cwd=folder,env=env,capture_output=True,stdin=subprocess.DEVNULL,timeout=25,
              creationflags=subprocess.CREATE_NO_WINDOW)
    build=subprocess.run([csc,'/nologo','/noconfig','/r:System.dll,System.Core.dll,System.Drawing.dll',
                          '/target:exe','/platform:x64','/out:Replay.exe',HERE/'Lease.cs',HERE/'Next.cs' if legacy else '/define:PATCHED',*names],**opts)
    if build.returncode:
        import re
        print("REVIEW recovery compile",re.findall(rb'CS[0-9]{4}',build.stdout)[:10])
        return 2
    replay=subprocess.run([folder/'Replay.exe'],**opts)
    for line in replay.stdout.decode('ascii','replace').splitlines():
        if line.startswith(('PASS ','FAIL ','ISSUE ','OBSERVED ')):print(line)
    if replay.returncode not in (0,1):return 2
    return replay.returncode if '--strict' in sys.argv else 0
if __name__=='__main__':
    try:
        with TemporaryDirectory(dir=HERE,prefix='replay-') as temp:
            sys.exit(run(Path(temp)))
    except (ValueError,OSError,subprocess.SubprocessError):
        print("REVIEW changed recovery sources or dependency")
        sys.exit(2)
