"""Run pinned production policy checks in an owned Windows test directory."""
import hashlib
import os
from pathlib import Path
import re
import subprocess
import sys
from tempfile import TemporaryDirectory

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
PINS = {
    'Shell.cs': '45505AAAB3E2EA7F416C3253386C6C734FD9DE8E3DB37AC0BD29168B25D34C28',
    'ScreenCoverage.cs': 'D0DB5A95CD849F9AE654F1619FE833EA359F726448AE180E5A08C0443A9D92FA',
    'DesktopVisibility.cs': 'B1C47573C72921DF703D33A74AA35BB4084439692F85E38DFDDC1356B4F15C68',
    'LayerRecovery.cs': 'D6C85C9B627CE91060CD2B2BA19EC7E1F6E00DBE12C5ED77ED34BCDD3702FC8D',
}
BRIDGE = 'FFC134987EC8EF3B5F0264A561B13B0A27E8F6E845A98E9BAB9C82E1EEF4FFE7'
LAUNCH = 'FB3481F7208A2B9994091B4AE312658F2CCE0D5C3BE67520C0269C57D98E6B17'
PRODUCT = '582DC96CC5F8E9A9E326A19E1C59F370C9EFEAA2AAC3EE36E4B467318611F433'
SDK = '5EA526BBD728ADDA0DA4D31219267E96460494A427E4894C4E09D9F320F4B9AA'


def source(rel, expected=None, limit=2**21):
    p = ROOT / rel
    if p.resolve() != p or p.stat().st_nlink != 1 or p.stat().st_size > limit:
        raise ValueError('invalid source')
    data = p.read_bytes()
    if expected and hashlib.sha256(data).hexdigest().upper() != expected:
        raise ValueError('unreviewed input')
    return data


def child(tmp, args, payload=b'', expected=0):
    env = {k:os.environ[k] for k in ('SystemRoot','ProgramFiles')}
    env.update(TMP=str(tmp), TEMP=str(tmp), USERPROFILE=str(tmp), LOCALAPPDATA=str(tmp))
    run = subprocess.run(args,cwd=tmp,env=env,input=payload,timeout=20,
                         capture_output=True,creationflags=subprocess.CREATE_NO_WINDOW)
    if run.returncode!=expected:
        codes = re.findall(rb'CS[0-9]{4}',run.stdout+run.stderr)
        print('FAIL test exit',run.returncode,'compiler codes',codes[:5])
        if args[0] == tmp/'Probe.exe':
            print(run.stdout.decode('ascii','replace')[:450])
        return 1
    for line in run.stdout.decode('ascii','replace').splitlines():
        if line.startswith(('PASS ','OBSERVED ')):
            print(line)
    return 0


def windows(tmp):
    compiler = Path(os.environ['SystemRoot'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    for key,sha in PINS.items():
        (tmp/key).write_bytes(source('desktop/'+key,sha))
    args = [compiler,'/nologo','/noconfig','/platform:x64','/target:exe','/codepage:65001',
            '/r:System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll,Accessibility.dll',
            '/out:Probe.exe','/win32manifest:'+str(HERE/'WindowProbe.manifest'),
            HERE/'WindowProbe.cs',*PINS.keys()]
    return child(tmp,args) or child(tmp,[tmp/'Probe.exe'])


def launcher(tmp):
    # Reviewed self-test only. No actual build script, host, data or credentials copied.
    fixture = tmp/'desktop/launcher'
    fixture.mkdir(parents=True)
    (tmp/'desktop/build.ps1').write_bytes(b'# inert placeholder')
    (fixture/'Amadeus.ico').write_bytes(source('desktop/launcher/Amadeus.ico'))
    data = source('desktop/launcher/Amadeus.exe',LAUNCH)
    for path in (fixture/'Amadeus.exe',tmp/'Amadeus.exe'):
        path.write_bytes(data)
        code = child(tmp,[path,'--self-test'])
        if code:
            return code
    print('PASS reviewed desktop/launcher EXE --self-test at two synthetic paths, no product launch')
    return 0


def integrated(tmp):
    # Only the reviewed --check path. No --check-build, windows, mutex checks,
    # shell, host, service, WebView runtime, user profile or live configuration.
    data=source('Amadeus.exe',PRODUCT)
    if data!=source('integration/test-output/launcher-build/Amadeus.exe',PRODUCT):
        raise ValueError()
    release=re.findall(rb'(?:[A-F0-9]{64}\r?\n){2}(?:[A-Za-z0-9_.]+\.cs\r?\n)*',data)
    if len(release)!=1:
        raise ValueError()
    inputs=release[0].decode('ascii').splitlines()[2:]
    if len(inputs)!=70 or not all(re.fullmatch(r'[a-zA-Z][\w.]*\.cs',s) for s in inputs):
        raise ValueError()
    def put(rel,raw=b'test'):
        p=tmp/rel
        p.parent.mkdir(parents=True,exist_ok=True)
        p.write_bytes(raw)
    put('Amadeus.exe',data)
    exe=tmp/'Amadeus.exe'
    # A dummy venv entry short-circuits FindPython. Missing service markers
    # stop ServiceCheck before interpreter metadata is inspected.
    put('.venv/Scripts/python.exe',b'')
    def check(code):
        return child(tmp,[exe,'--check'],expected=code)
    if check(4):
        return 1
    for rel in ('avatar/index.html avatar/kurisu2d/index.html avatar/kurisu2d/style.css '
                'avatar/kurisu2d/bundle.js desktop/bridge.js desktop/NativeLayout.js '
                'desktop/wallpaper/mac/shell.css desktop/wallpaper/mac/shell.js '
                'desktop/wallpaper/native-shelf/menu.css desktop/wallpaper/native-shelf/index.html '
                'desktop/wallpaper/native-shelf/shelf.js desktop-orbit/layout.js desktop-orbit/orbit.js '
                'desktop-orbit/orbit.css desktop-orbit/pointers.js').split():
        put(rel)
    for rel in ('Amadeus.Desktop.exe Amadeus.Actions.dll Microsoft.Web.WebView2.Core.dll '
                'Microsoft.Web.WebView2.WinForms.dll WebView2Loader.dll').split():
        put('desktop/bin/'+rel)
    if check(5):
        return 1
    put('desktop/.cache/native-rebuild')
    put('desktop/build.ps1',b'# inert')
    if check(6):
        return 1
    sdk='desktop/.cache/WebView2.1.0.3537.50.nupkg'
    put(sdk,source(sdk,SDK,16<<20))  # local package for digest only, never extracted
    put('desktop/app.manifest')
    for f in inputs:
        put('desktop/'+f)
    for stem in 'Engine Protocol NativeText Catalog Agenda Devices Files Motion Windows'.split():
        put('system-actions/'+stem+'.cs')
    for stem in ('OrbitCatalog','OrbitHost','OrbitPicker'):
        put('desktop-orbit/native/'+stem+'.cs')
    if check(10):
        return 1
    transaction='desktop/.amadeus-'+'0'*32+'/upgrade.pending'
    put(transaction,b'pending-fixture')
    if check(6) or (tmp/transaction).read_bytes()!=b'pending-fixture':
        return 1
    (tmp/transaction).unlink()
    put('desktop/Unexpected.cs')
    if check(6):return 1
    if ((tmp/'desktop/bin/Amadeus.Desktop.exe').read_bytes()!=b'test'
        or (tmp/'desktop/.cache/native-rebuild').read_bytes()!=b'test'):
        return 1
    print('PASS root Amadeus.exe copy --check: missing=4 mismatch=5 noSDK=6 pending=10 journal=6 extraSource=6, no launch')
    return 0


def bridge(tmp):
    node = Path(os.environ['ProgramFiles'])/'nodejs/node.exe'
    return child(tmp,[node,HERE/'frame.cjs'],source('desktop/bridge.js',BRIDGE))


def main():
    codes = []
    for test in (windows,bridge,launcher,integrated):
        try:
            with TemporaryDirectory(dir=HERE,prefix='isolated-') as folder:
                codes.append(test(Path(folder)))
        except (ValueError,OSError,subprocess.SubprocessError) as exc:
            print('REVIEW',test.__name__,type(exc).__name__,'check source version or dependencies')
            codes.append(2)
    return max(codes)


if __name__ == '__main__':
    sys.exit(main())
