"""Run the production preferences, menu, PCM stage and local IPC in a disposable profile.
No tray icon, desktop launch, sound output, network or live model is required.
"""
import os, shutil, subprocess, tempfile, venv
from pathlib import Path
here=Path(__file__).resolve().parent
work=here.parents[1]
root=Path(os.environ.get("AMADEUS_PREFS_SOURCE",work))
def source(name):
    path=work/'desktop'/name
    return path if path.exists() else root/'desktop'/name
def run(*args,timeout=35):
    try:
        result=subprocess.run(args,cwd=d,env=env,capture_output=True,timeout=timeout,creationflags=subprocess.CREATE_NO_WINDOW)
    except subprocess.TimeoutExpired as exc:
        for output in (exc.stdout,exc.stderr):
            if output:print(output.decode('utf-8',errors='replace'),flush=True)
        raise
    for output in (result.stdout,result.stderr):
        if output:print(output.decode('utf-8',errors='replace'),flush=True)
    result.check_returncode()
with tempfile.TemporaryDirectory() as directory:
    d=Path(directory)
    env={**os.environ,"USERPROFILE":directory,"TMP":directory,"TEMP":directory}
    venv.EnvBuilder(with_pip=False).create(d/'vibevoice_env')
    conv=d/'conversation'
    conv.mkdir()
    shutil.copyfile(root/'conversation/gsv_worker.py',conv/'gsv_worker.py')
    (conv/'gsv_engine.py').write_text("""import os,time
from pathlib import Path
class GsvEngine:
    def __init__(self):
        Path('started').write_text(str(os.getpid()))
        while not Path('finish').exists():
            if Path('fail').exists():raise RuntimeError('test model failure')
            time.sleep(.02)
""",encoding='utf8')
    (conv/'gsv_cache.py').write_text("""def read_fixed(text,locale):
    raise AssertionError('warm-up should not request text')
""",encoding='utf8')
    folder=Path('conversation/.voice_cache/gsv-v5turbo-v1')
    (d/folder).mkdir(parents=True)
    for key in ['wave.ja-JP.wav','wave.zh-CN.wav']:
        shutil.copyfile(root/folder/key,d/folder/key)
    timeline=source('JapaneseTimeline.cs').read_text(encoding='utf-8-sig')
    menu=timeline[timeline.index('        static string VoiceLabel'):timeline.index('        // Only split')]
    (d/'Menu.cs').write_text('using System;using System.Windows.Forms;namespace Amadeus {sealed partial class ControlWindow {'+menu+'}}',encoding='utf8')
    compiler=Path(os.environ["WINDIR"])/"Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    run(compiler,'/nologo','/langversion:5','/platform:x64','/codepage:65001','/r:System.Windows.Forms.dll',
        '/r:System.Drawing.dll','/r:System.Web.Extensions.dll','/out:Check.exe',here/'Check.cs','Menu.cs',
        *[source(k+'.cs') for k in ['VoiceStartup','JapaneseSource','GsvPipe','LocalJapaneseAudio']])
    run(d/'Check.exe')
    print("PASS isolated voice preferences and model readiness")
