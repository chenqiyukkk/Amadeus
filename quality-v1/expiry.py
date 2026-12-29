"""Replay the production icon-cache decision and preferences cleanup with a virtual clock."""
from pathlib import Path
from tempfile import TemporaryDirectory
import sys,os,subprocess
sys.path.insert(0,str(Path(__file__).resolve().parent))
from probe import HERE,source,child
def cut(code,a,b):
    if code.count(a)!=1:raise ValueError()
    tail=code[code.index(a):]
    return tail[:tail.index(b)]
def run(tmp):
    policy=source('desktop/DesktopVisibility.cs','B1C47573C72921DF703D33A74AA35BB4084439692F85E38DFDDC1356B4F15C68').decode('utf-8-sig')
    chrome=source('desktop/DesktopChrome.cs','69E435CBC6E7FFE289C72397760AF6093B93A8E71D16DD492214742E9A951391').decode('utf-8-sig')
    prefs=source('desktop/Preferences.cs','A99D2355A0A59ACC62CF99CC4E3D1E0B4AAFE5C79C773910D48CA00E6C8B2920').decode('utf-8-sig')
    code=(HERE/'Expiry.cs.in').read_text(encoding='utf8')
    for label,fragment in dict(
        limits=cut(policy,'const int RefreshMs',';')+';',
        observe=cut(policy,'if (pending != null && pending.IsCompleted)','return CheckInput(d, wasShowing);')+'return CheckInput(d, wasShowing);',
        hide=cut(chrome,'if(preferences!=null && (!show || !free(preferences.Bounds)))','var obstacles='),
        close=cut(prefs,'void ClosePreferences()','void ShowPreferences(')).items():
        if not fragment or code.count('@'+label)!=1:raise ValueError()
        code=code.replace('@'+label,fragment)
    if any(v in code for v in ('System.IO','DllImport','System.Net','Windows.Forms','System.Diagnostics')):raise ValueError()
    (tmp/'Expiry.cs').write_text(code,encoding='utf8')
    csc=Path(os.environ['SystemRoot'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if child(tmp,[csc,'/nologo','/noconfig','/r:System.dll','/out:Expiry.exe','Expiry.cs']):return 2
    root=os.environ['SystemRoot']
    proc=subprocess.run([tmp/'Expiry.exe'],cwd=tmp,env=dict(SystemRoot=root,TEMP=str(tmp),TMP=str(tmp),USERPROFILE=str(tmp)),
                        timeout=15,stdin=subprocess.DEVNULL,capture_output=True,creationflags=subprocess.CREATE_NO_WINDOW)
    rows=proc.stdout.decode('ascii').splitlines()
    if proc.returncode or len(rows)!=2 or not all(s.startswith(('PASS ','OBSERVED ')) for s in rows):return 2
    for row in rows:print(row)
    return int('--strict' in sys.argv and any(s.startswith('OBSERVED ') for s in rows))
if __name__=='__main__':
    try:
        with TemporaryDirectory(dir=HERE,prefix='expiry-') as t:sys.exit(run(Path(t)))
    except (ValueError,OSError,subprocess.SubprocessError):
        print('REVIEW changed visibility branch or compiler')
        sys.exit(2)
