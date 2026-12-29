"""Verify pinned project records. Never take an input path from a log."""
import hashlib,json,re,sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from probe import source
import audit as q

NATIVE='integration/test-output/native-20261227-000811/'
PINS={
    'native-entry.txt':'7E6EC10F7CE73875CC9704DF7D8089B78FDB7287D740749E4469DE0C610FF336',
    'root-entry.txt':'22E9D772B64E5EA38F7A3BDDC4E5C909FFDA40109566541CA6D230FB645A7F98',
    'native-desktop.txt':'AC707AFBF44FC4741820F9D85346D86F5E9D928F8B63BA01265CA49F603E2B8C',
    'native-witness.txt':'FABD7115AA48AF8A763C3695C88F164FBCF9A78501A7EBA308FD63A1D8DEA6A9',
    'native-after.txt':'A1DBA7123FCDF4222067A57ED32F585AB9BDE1BDB749298BDFE609442000299B',
    'source.sha256':'CCDC6151D6502E33980EFB3ABF032338F940D04A6EF52ADC6F687863C2B20E13',
    'installed-experience.txt':'3B6B3F1622387A8C6D91631E2CEF7C69468CD7D8E8D7D2860CAA9CD35628F402',
    'root-experience.txt':'3C59E71F9BEF67F36A541942EBFF51285EC43C3B3EC6063FD25D66038BA305CD'}

LATEST='integration/test-output/native-20261227-002508/'
TIDE='integration/test-output/tide-v3/'
LIVE={
    'native-after.txt':'CEDEC8CC30CFF976C8E03CE69E9BA6D361064CD2B54B6BB4270DF178D67BB9C8',
    'native-desktop.txt':'79CE8DAE0E30936BD0E49C0F39B94BD610FB0C644C18924F8C38721EA31BBB89',
    'native-entry.txt':'C4898AE69BCF0CB18EC98123A3F204452CDBA80A02DFE373509789D283B3AEB6',
    'native-witness.txt':'C84D4C1D53031190E897894FB139333E6F00D78E5A0BAAB5DD7BC8A68D7BBCEB'}
RECORD={
    'source.sha256':'360FF0A9148E5AF222DADB8555E7BF974CF33C7E06A0F44958D357969A3135A8',
    'installed.txt':'8F62A65581BFDD46CA6022CE4199BD7149032BE2D2DDEED312AC5D3FBF397558',
    'product-entry.txt':'5DB4A04FA407B8BB02F3BC9F7F435E99A0419344F10433DEF722955AF615419E',
    'native-experience.txt':'1A37635A2E15E7A208E938AD96D4BC6735EED4E72A3641A85B800899998BB631',
    'before-launcher-experience.txt':'482EC94B5E05F44C18AB46A86E3A11ACDFA4B2FC0F1068076B6FBBE3CC2DAC4D',
    'timing.csv':'256D43C4C2AD3CF458D54AEEF6CDD3B85B78A25FF33C239DE566CAD0878DB210',
    'product-video.txt':'A17F7D423DBC013977CCDF873739D7162DA1E3843E73D8FED1AA0DCE45758396'}
SCRIPTS={
    'desktop/bridge.js':'FFC134987EC8EF3B5F0264A561B13B0A27E8F6E845A98E9BAB9C82E1EEF4FFE7',
    'desktop/NativeLayout.js':'650725C70E45DFEC25F2BF9740876DA7BA422148DBA7E1BA7EAD86BAE5CE6700',
    'desktop/actor-baked.js':'4F18371A30030AD0511A4FDAE7C0B681573520A6D8A43B9BFF4C72C4363F0A28'}
def need(ok):
    if not ok:raise ValueError()
def inventory(data):
    result={}
    for line in data.splitlines():
        digest,rel=line.split('  ')
        need(re.fullmatch(q.HEX,digest) and re.fullmatch('[A-Za-z0-9_./-]+',rel)
             and not rel.startswith('/') and '..' not in rel and rel not in result)
        result[rel]=digest.upper()
    return result

def witness(data,run,rows):
    """Only counts printed state changes inside a proven reveal interval."""
    transitions=[t for t,s in rows if s.startswith(('recover source=','detached ','shutdown '))]
    output=[]
    for mount in run['mounts']:
        shown=q.stamp(mount.get('shown'))
        until=next((t for t in transitions if t and shown and t>shown),None)
        if not until or not mount.get('layer') or not run.get('pid'):continue
        for line in data.splitlines():
            item=q.STAMP.match(line)
            if not item or not item[2] or not (ts:=q.stamp(item[1])) or not shown<=ts<until:continue
            v=item[2]
            if ('Live project host verified. Progman[DefView>Amadeus>WorkerW]' not in v
                or q.number(v,'projectPid')!=run['pid'] or q.number(v,'layer')!=mount['layer']):continue
            visible=all(q.flag(v,n) is True for n in ('visible','webViewVisible','alpha255','rootUncloaked','listEnabled','enum'))
            unobstructed=q.flag(v,'foregroundIsDesktop') is True
            hit=re.search(r' WindowFromPointList=(\d+)/(\d+) ',v)
            output.append(dict(time=item[1],layer=mount['layer'],visibleAndEnabled=visible,
                    ordinary=q.number(v,'topLevelOrdinary'),foregroundDesktop=unobstructed,
                    desktopListEvidence=bool(visible and unobstructed and hit and 0<int(hit[1])<=int(hit[2]))))
    return output

def session(text,disk):
    groups=list(q.sessions(text))
    need(len(groups)==1)
    return q.analyze(groups[0],disk),groups[0]

def isolated(data,disk):
    run,rows=session(data,disk)
    need(run['kind']=='isolated' and run.get('isolatedCompleted') and len(run['mounts'])==1)
    x=run['mounts'][0]
    withdraw=next((t for t,s in rows if s.startswith('orbit fault=withdraw ') and
                  q.number(s,'layer')==x.get('layer') and q.flag(s,'permission') is False),None)
    detached=next((t for t,s in rows if s.startswith('orbit fault=detached layerGone=True')),None)
    return dict(pid=run['pid'],layer=x.get('layer'),host=run['host'],actions=run['actions'],build=run['build'],
        orbit=run['orbitBuild'],actor=run.get('actor'),motion=run.get('motion'),ui=run['ui'],
        loaded={k:x.get(k) for k in ('bridge','layout','bundle','bytes')},
        frameAckMs=x['frameAckMs'],restoreMs=x['restoreMs'],controlsMs=run.get('isolatedControlsMs'),
        failedMount='PASS failed B mount cannot expose or release A draft' in data,
        returnA='PASS A to failed B to verified A keeps the same private draft and history' in data,
        parked='PASS disable controls while already hidden keeps the draft' in data,
        offscreenDetachMs=q.delta(withdraw,detached),
        disposedOnce='PASS fault disposed owned layer and renderer exactly once, preserved offscreen parent' in data,
        ordinary=run.get('ordinarySamples'),parserWarnings=run['warnings'],mountWarnings=x['warnings'])

def archive(v3=True):
    base,pins=(LATEST,LIVE) if v3 else (NATIVE,PINS)
    data={name:source(base+name,digest).decode('utf-8-sig') for name,digest in pins.items()}
    receipt='desktop/bin/Amadeus.build'
    if v3:
        data.update({name:source(TIDE+name,digest).decode('utf-8-sig') for name,digest in RECORD.items()})
        installed=inventory(data['installed.txt'].partition('\n')[2])
        listing=inventory(data['source.sha256'])
        need(len(listing)==162 and all(listing.get(name)==digest for name,digest in SCRIPTS.items()))
        need(all(listing[name]==installed[name] for name in ('Amadeus.exe',q.FILES['host'],q.FILES['actions'],receipt)))
        # This exact project-only manifest is pinned before accepting any relative path.
        # Changes invalidate source attribution, without altering the archived event.
        changed=[rel for rel,sha in listing.items()
                 if hashlib.sha256(source(rel,limit=64<<20)).hexdigest().upper()!=sha]
        data['installed-experience.txt']=data['native-experience.txt']
        data['root-experience.txt']=data['before-launcher-experience.txt']
        film=data['product-entry.txt']
        need('entry=Amadeus.exe SHA256='+listing['Amadeus.exe'] in film and
             'installed-host-sha256='+listing[q.FILES['host']] in film and
             re.search(r' --record-experience pid=\d+ exit=0',film))
        need(all(name+' SHA256='+RECORD[name] in data['product-video.txt']
            for name in ('product-entry.txt','native-experience.txt','timing.csv')))
        need('PASS Tide Shell stock icons clear actor, Dock and reserved chat count=14' in data['native-experience.txt'])
        need('PASS glass sampled from the restored screen before rebuilding controls' in data['native-experience.txt'])
    else:
        listing=inventory(data['source.sha256'])
    prefix='' if v3 else base+'frozen/'
    for rel in [q.FILES[k] for k in ('launcher','host','actions')]+[receipt]:
        source(prefix+rel,listing[rel],32<<20)
    digests=source(prefix+receipt,listing[receipt]).decode('ascii').splitlines()
    need(digests==[listing[q.FILES[k]] for k in ('host','actions')])
    meta=data['native-entry.txt']
    command=('Amadeus.exe' if v3 else 'Start-Amadeus.cmd')+' --verify-native'
    invocation=q.stamp(re.search(q.TS+' '+re.escape(command),meta)[1])
    completion=q.stamp(re.search(q.TS+' --verify-native exit=0',meta)[1])
    need('entry='+listing['Amadeus.exe'] in meta and 'after --check exit=0' in meta and 'pending=False' in meta
         and all(sha in meta for sha in digests))
    disk=q.disk()
    raw=data['native-desktop.txt']
    run,rows=session(raw,disk)
    need(run['kind']=='controlled-native' and run.get('mock') and run.get('muted') and
         invocation<=q.stamp(run['start'])<q.stamp(run['shutdownAt'])<=completion and
         run.get('shutdown')==dict(layerGone=True,disposed=True))
    need([run['host'],run['actions']]==digests and q.stamp(run['build'])<=q.stamp(run['start']))
    need(len(run['mounts'])==2)
    a,b=run['mounts']
    need(a['layer']!=b['layer'] and b['oldLayer']==a['layer'] and b['sameDisplay'] and b.get('reused')
         and a.get('servicePid') and a['servicePid']==b.get('servicePid') and b['recovery']=='test-recreate-owned-layer')
    observations=witness(data['native-witness.txt'],run,rows)
    stats=re.search(r'count=(\d+) same=(\d+) hostForeground=(\d+)',data['native-witness.txt'])
    need(stats and int(stats[1])>0 and stats[1]==stats[2] and stats[3]=='0')
    need(observations and all(s['ordinary']==0 for s in observations))
    player=isolated(data['installed-experience.txt'],disk)
    preliminary=isolated(data['root-experience.txt'],disk)
    need(player['pid']!=run['pid'] and all(run[k]==player[k] for k in ('host','actions','build')))
    asset='baked' if (run.get('actor') or [None])[0]=='baked' else 'bundle'
    if v3:
        need(run['orbitBuild']==player['orbit']=='v3' and asset=='baked' and len(source(q.FILES[asset],SCRIPTS[q.FILES[asset]],32<<20))==a.get('bytes'))
        need(run['actor']==player['actor'] and run['motion']==player['motion'] and
             run['motion']==dict(theme='orbit-v3/Tide',seconds=132,dip=68,reduced=False))
        need('observed screen coverage=True (automatic pause suppressed during bounded probe)' in raw)
        need('PASS pause suspended WebView2 and hid layer' in raw)
        need('orbit=active' not in raw and 'orbit=active' not in data['native-experience.txt'])
        need(len(run['mounts'])==2 and not run['warnings'] and run['pid']!=preliminary['pid'])
        need(player['parserWarnings']==['detached'] and not player['mountWarnings'] and player['disposedOnce'])
        release=re.findall(rb'(?:[A-F0-9]{64}\r?\n){2}(?:[A-Za-z0-9_.]+\.cs\r?\n)*',source('Amadeus.exe',listing['Amadeus.exe']))
        need(len(release)==1 and release[0].decode('ascii').splitlines()[:2]==digests)
        for path,digest in SCRIPTS.items():source(path,digest,32<<20)
    expected={k:(SCRIPTS if v3 else listing)[q.FILES[k if k!='bundle' else asset]] for k in ('bridge','layout','bundle')}
    for m in (a,b,player['loaded']):
        need(all(m.get(k)==v for k,v in expected.items()) and m.get('bytes')==a.get('bytes'))
    for m in (a,b):
        need(m['preview'] is False and m['foregroundUnchanged'] is True and
             any(s['layer']==m['layer'] and s['visibleAndEnabled'] for s in observations))
    frames=re.findall(r'PASS (attached|resumed|recovered) WebView2 frames (\d+) -> (\d+) rate=(\d+)',raw)
    need([s[0] for s in frames]==['attached','resumed','recovered'] and all(int(i)<int(j) for _,i,j,_ in frames))
    return dict(base=base,filesChecked={**pins,**(RECORD if v3 else {})},manifestEntries=len(listing),
        sourceDrift=changed if v3 else None,receipt=digests,
        root=listing['Amadeus.exe'],rootEarlierOffscreen=dict(pid=preliminary['pid'],host=preliminary['host'],
        sameInstalledPair=[preliminary['host'],preliminary['actions']]==digests),
        nativeEntry=command,normalDoubleClickVerified=False,recordBase=TIDE if v3 else base,
        recordEntryPid=int(re.search(r' --record-experience pid=(\d+) exit=0',film)[1]) if v3 else None,
        directParentLink=False,
        reportedObstruction='observed screen coverage=True' in raw,
        coverageAutoPauseSuppressed='automatic pause suppressed during bounded probe' in raw,
        orbitActiveEvidence='orbit=active' in raw,glassSampleMs=run.get('glassSampleMs'),
        native={k:run.get(k) for k in ('start','pid','build','host','actions','ui','orbitBuild','actor','motion','displays',
        'mock','muted','shutdown','shutdownAt','warnings','hierarchyHits','ordinarySamples')},
        layers=[{k:m.get(k) for k in ('layer','shown','servicePid','reused','covered','preview','foregroundUnchanged',
                'attachToRevealMs','recoverToRevealMs','recovery','oldLayer','dpi','bytes','bundle','bridge','layout')} for m in (a,b)],
        witnessPolls=int(stats[1]),witnessForegroundUnchanged=int(stats[2]),witnessBoundChanges=observations,
        foregroundListObserved=any(s['desktopListEvidence'] for s in observations),
        rendererCounters=frames,slotReleased='PASS background slot vacant after exit' in raw,
        sameBuildOffscreen=player,installedMatchesNow=digests==[disk.get('host'),disk.get('actions')])

if __name__=='__main__':
    try:
        report=archive('--v2' not in sys.argv)
        if '--json' in sys.argv:print(json.dumps(report,indent=2))
        else:
            print('PASS archive',report['nativeEntry'],'PID',report['native']['pid'],report['native']['orbitBuild'],
                  'same build isolated PID',report['sameBuildOffscreen']['pid'])
            print('OBSERVED foreground list',report['foregroundListObserved'],'ordinary double-click unverified')
        if report['sourceDrift']:
            if '--json' not in sys.argv:print('REVIEW inputs changed since recording',report['sourceDrift'])
            sys.exit(2)
    except (OSError,ValueError,KeyError,TypeError,AttributeError,IndexError):
        print('REVIEW frozen evidence changed or incomplete')
        sys.exit(2)
