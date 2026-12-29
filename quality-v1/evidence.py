"""Read 01's frozen 23:20 evidence set. Never execute any product path."""
import sys
import re
import json
import hashlib
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from probe import source
import audit

BASE='integration/test-output/glass-2320/'
PINS={
    'native-experience.txt':'BFC1DA7E44713B18C1ED666B6E4EB0534C5631EB0CF798E42CBD5A9C92BA594C',
    'product-entry.txt':'DD7CEEB5669B97A995A80A274096AC5DD8B6D8019B33EC4277621AC87BAB1D1F',
    'source.sha256':'32135F30089E17989A25BB55C9CDD8AF38C04FB4EEAF3F156CBEEF01380D554B',
}

def archive():
    fixed={k:source(BASE+k,v).decode('utf-8-sig') for k,v in PINS.items()}
    entries={}
    # The exact reviewed inventory of 86 project files is pinned above.
    # No file paths are taken from live logs or from unreviewed inventories.
    for line in fixed['source.sha256'].splitlines():
        digest,rel=line.split('  ')
        if (not re.fullmatch('[A-F0-9]{64}',digest) or not re.fullmatch('[A-Za-z0-9_./-]+',rel)
            or rel.startswith('/') or '..' in rel or rel in entries):
            raise ValueError()
        entries[rel]=digest
    if len(entries)!=86:raise ValueError()
    differences=[]
    for rel,digest in entries.items():
        if hashlib.sha256(source(rel,limit=32<<20)).hexdigest().upper()!=digest:
            differences.append(rel)
    meta=fixed['product-entry.txt']
    checks={}
    for step in ('check','check-build','record-experience'):
        matches=re.findall(audit.TS+' --'+step+r' pid=(\d+) exit=(\d+)',meta)
        if len(matches)!=1:raise ValueError()
        t,pid,code=matches[0]
        checks[step]=dict(completed=t,pid=int(pid),code=int(code))
    hostlog=fixed['native-experience.txt']
    runs=list(audit.sessions(hostlog))
    if len(runs)!=1:raise ValueError()
    r=audit.analyze(runs[0],audit.disk())
    if r['kind']!='isolated' or len(r['mounts'])!=1:raise ValueError()
    layer=r['mounts'][0]
    start=audit.stamp(r['start'])
    consistent=(audit.stamp(checks['check-build']['completed'])<=audit.stamp(r['build'])<=start
                <=runs[0][-1][0]<=audit.stamp(checks['record-experience']['completed']))
    launcher=re.search(r'entry=Amadeus\.exe SHA256=([A-F0-9]{64})',meta)[1]
    installed=re.search(r'installed-host-sha256=([A-F0-9]{64})',meta)[1]
    assets={k:layer.get(k)==entries[audit.FILES[k]] for k in ('bridge','layout','bundle')}
    result=dict(kind='isolated',archiveDigests=PINS,filesCompared=len(entries),changedSinceArchive=differences,
        missingFromManifest=['system-actions/*.cs','desktop-orbit/native/*.cs','conversation/server.py'],
        loggedRoot=launcher,launcherListed=launcher==entries['Amadeus.exe'],steps=checks,
        timeConsistent=consistent,directParentLink=False,installedAtRecording=installed,
        pendingAtRecording='cold-update-pending=True' in meta,isolatedPid=r['pid'],isolatedHost=r['host'],
        isolatedActions=r.get('actions'),isolatedLayer=layer.get('layer'),assetsMatchManifest=assets,
        layerCounts=layer['counts'],frameAckMs=layer['frameAckMs'],restoreMs=layer['restoreMs'],
        controlsMs=r.get('isolatedControlsMs'),sameCard=r.get('isolatedDraftAssertion'),
        swap=r.get('isolatedSwapAssertion'),shutdown=r.get('shutdown'),sessionAssets=layer.get('sessionAssets'),
        sessionReused=layer.get('reused'),warnings=r['warnings']+layer['warnings'])
    ok=(consistent and result['launcherListed'] and all(assets.values()) and installed!=r['host']
        and r.get('actions') and r.get('isolatedCompleted') and result['sameCard'] and result['swap']
        and r.get('shutdown',{}).get('layerGone') and r.get('shutdown',{}).get('disposed')
        and [v['code'] for v in checks.values()]==[10,0,0] and len(layer['frameAckMs'])==3
        and layer['counts'].get('exposed-draft-without-focus')==3 and not result['warnings'])
    return result,bool(ok)

if __name__=='__main__':
    try:
        r,ok=archive()
        if '--json' in sys.argv:print(json.dumps(r,indent=2))
        else:
            print('PASS' if ok else 'FAIL','archived 23:20 isolated session',r['isolatedPid'],
                  'timing and digest check only, direct launcher-child relation not logged')
            print('OBSERVED current project inputs differing from archive',len(r['changedSinceArchive']))
        sys.exit(0 if ok else 1)
    except (ValueError,OSError,AttributeError,KeyError,TypeError,IndexError):
        print('REVIEW 23:20 evidence folder changed or incomplete')
        sys.exit(2)
