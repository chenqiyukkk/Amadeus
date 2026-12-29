from pathlib import Path
import os, shutil, subprocess, tempfile, zipfile, hashlib
here=Path(__file__).resolve().parent
root=here.parents[1]
src=root/'desktop'
csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
common=[csc,'/nologo','/langversion:5','/codepage:65001','/platform:x64','/optimize+','/r:System.Drawing.dll','/r:System.Web.Extensions.dll']
with tempfile.TemporaryDirectory(dir=here) as d:
    tmp=Path(d)
    env=dict(os.environ,TEMP=d,TMP=d)
    def run(*args):
        subprocess.run(args,cwd=d,env=env,check=True,timeout=60)
    pkg=src/'.cache/WebView2.1.0.3537.50.nupkg'
    assert hashlib.sha256(pkg.read_bytes()).hexdigest().upper()=='5EA526BBD728ADDA0DA4D31219267E96460494A427E4894C4E09D9F320F4B9AA'
    refs=['Microsoft.Web.WebView2.'+name+'.dll' for name in ('Core','WinForms')]
    with zipfile.ZipFile(pkg) as z:
        for ref in refs: (tmp/ref).write_bytes(z.read('lib/net462/'+ref))
    meta=Path(os.environ['WINDIR'])/'System32/WinMetadata'
    (tmp/'Organization.g.cs').write_text((src/'Organization.cs').read_text(encoding='utf-8-sig').replace('internal sealed class Organization : IDisposable','internal sealed partial class Organization : IDisposable'),encoding='utf-8')
    run(*common,'/target:library','/out:Actions.dll','/r:System.Management.dll','/r:System.Runtime.dll','/r:System.Security.dll',*('/r:'+str(meta/('Windows.'+n+'.winmd')) for n in ('Foundation','Media')),'Organization.g.cs',src/'SystemRequests.cs',src/'ShellItems.cs',*(root/'system-actions'/(n+'.cs') for n in 'Engine Protocol NativeText Catalog Agenda Devices Files Motion Windows'.split()))
    sources=list(src.glob('*.cs'))
    if (src/'FrameVault.cs').is_file() and not (src/'EnsembleCatalog.cs').exists():
        sources.append(root/'avatar/offline-stage/ensemble/EnsembleCatalog.cs')
    run(*common,'/target:winexe','/out:CompileOnly.exe','/r:Accessibility.dll','/r:System.Windows.Forms.dll','/r:System.Net.Http.dll','/r:LocalActions=Actions.dll',*('/r:'+ref for ref in refs),*sources,*(root/'desktop-orbit/native'/('Orbit'+n+'.cs') for n in ('Catalog','Host','Picker')))
    print('PASS isolated host compilation (never executed)',flush=True)
    for name,cut in [('AmbientLines','    internal sealed partial class ControlWindow'),('Conversation','    internal sealed class Conversation')]:
        code=(src/(name+'.cs')).read_text(encoding='utf-8-sig')
        (tmp/(name+'.cs')).write_text(code[:code.index(cut)]+'}',encoding='utf-8')
    native=(src/'NativeDesktop.cs').read_text(encoding='utf-8-sig')
    assert native.index('RestoreVoiceChoice();') < native.index('EnableSceneAccess();')
    timeline=(src/'JapaneseTimeline.cs').read_text(encoding='utf-8-sig')
    assert 'AmbientPlayback(null);' in timeline.split('void StopVoice(')[1]
    menu=timeline[timeline.index('        static string VoiceLabel'):timeline.index('        // Only split')]
    (tmp/'Menu.cs').write_text('using System;using System.Windows.Forms;namespace Amadeus {sealed partial class ControlWindow {'+menu+'}}',encoding='utf-8')
    sub=Path('conversation/.voice_cache/gsv-v5turbo-v1')
    (tmp/sub).mkdir(parents=True)
    catalog=(root/'conversation/companion_lines.tsv').read_text(encoding='utf-8-sig').splitlines()
    test_lines=tmp/'lines.txt'
    tests=[]
    for row in catalog:
        group,key,zh,ja=row.split('\t')
        tests.append(f'{group}\t{zh}\t{ja}\n')
        if key in ('wave','nod','raise_hand'):
            tests.append(f'Gesture\t{zh}\t{ja}\n')
    test_lines.write_text(''.join(tests),encoding='utf-8')
    run(*common,'/out:LibraryCheck.exe',src/'JapaneseSource.cs',here/'LibraryCheck.cs')
    run(tmp/'LibraryCheck.exe',root,test_lines)
    for key in (row.split('\t')[1] for row in catalog):
        for lang in ['ja-JP','zh-CN']:
            wav=sub/(key+'.'+lang+'.wav')
            shutil.copyfile(root/wav,tmp/wav)
    enum=next(line for line in (src/'ActorDrop.cs').read_text(encoding='utf-8-sig').splitlines() if 'enum DropStage' in line)
    (tmp/'DropStage.cs').write_text('namespace Amadeus {'+enum+'}')
    native_drop=(src/'NativeInteraction.cs').read_text(encoding='utf-8-sig')
    native_drop=native_drop[native_drop.index('        int dropSequence;'):native_drop.index('        async void TapActor(')]
    stage=(src/'Stage.cs').read_text(encoding='utf-8-sig')
    stage=stage[stage.index('        internal void Pickup('):stage.index('        string portrait=')]
    (tmp/'Pickup.cs').write_text('using System;using System.Threading.Tasks;namespace Amadeus {'
        'sealed partial class Stage {'+stage+'}sealed partial class ControlWindow {'+native_drop+'}}',encoding='utf-8')
    run(*common,'/r:System.Net.Http.dll','/r:System.Windows.Forms.dll','/out:Check.exe','DropStage.cs','Pickup.cs',src/'DropSpeech.cs',here/'DropChecks.cs','AmbientLines.cs','Conversation.cs','Menu.cs',src/'JapaneseSource.cs',src/'AmbientPlayback.cs',src/'VoiceStartup.cs',here/'Check.cs')
    run(tmp/'Check.exe')

    options=(src/'CompanionOptions.cs').read_text(encoding='utf-8-sig')
    body=options[options.index('        bool OwnsStroll('):]
    (tmp/'Stroll.cs').write_text('using System;using System.Threading.Tasks;namespace Amadeus {sealed partial class ControlWindow {\n'+body,encoding='utf-8')
    run(*common,'/out:Stroll.exe','/r:System.Net.Http.dll','Conversation.cs','Stroll.cs',
        src/'JapaneseSource.cs',here/'StrollChecks.cs')
    run(tmp/'Stroll.exe')

    (tmp/'Silent.cs').write_text('namespace Amadeus { class Silent { static void Main(){LocalJapaneseAudio.VerifySilent().GetAwaiter().GetResult();}}}')
    run(*common,'/out:Silent.exe','Silent.cs',src/'LocalJapaneseAudio.cs')
    run(tmp/'Silent.exe')
    print('PASS real output class with silent clock',flush=True)
    # Only the scheduler portion. NativeInvite now requires unrelated drag/drop dependencies.
    checks=(root/'integration/AmbientChecks.cs').read_text(encoding='utf-8-sig')
    (tmp/'Legacy.cs').write_text(checks[:checks.index('                Assert(typeof(NativeInvite)')]+checks[checks.index('                return 0;'):],encoding='utf-8')
    run(*common,'/r:System.Net.Http.dll','/r:System.Windows.Forms.dll','/out:Legacy.exe','AmbientLines.cs','Conversation.cs','Legacy.cs')
    run(tmp/'Legacy.exe')
