"""Recalculate warm and transient metrics from two frozen offline actor-only lab runs."""
import json,sys
from pathlib import Path
from statistics import median
sys.path.insert(0,str(Path(__file__).resolve().parent))
from integrated import SCRIPTS,source,need
LAB='avatar/kurisu2d/perf-lab/logs/'
PINS={'20261226-234947-baked-ac0df1.jsonl':'356D6B3E97CF3247C88B6AF151F29A8E8E0B99A9CC3CCBEAA9617DA9D8928FBB',
      '20261226-235458-baked-edd764.jsonl':'6571F9C83CD9777A1162736C2C60BA494A6A09A989E1FF58E278FB8B555FF16F'}
def compute():
    runs=[]
    warm=[]
    transients=[]
    for name,pin in PINS.items():
        raw=source(LAB+name,pin)
        records=[json.loads(line) for line in raw.decode('utf-8-sig').splitlines()]
        r={item['phase']:item for item in records}
        need(len(r)==len(records) and all(o['name']=='baked' for o in records))
        metadata=r['info']
        need(metadata['viewport']==[3840,2160])
        for key,path in [('bundle','desktop/actor-baked.js'),('bridge','desktop/bridge.js'),('layout','desktop/NativeLayout.js')]:
            need(metadata[key+'Sha256'].upper()==SCRIPTS[path])
        active=records[1:-1]
        need(all(o['stablePids'] for o in active) and all(a['startSecond']+a['seconds']<=b['startSecond'] for a,b in zip(active,active[1:])))
        need(r['paused']['frames']==0 and r['suspend']['suspended'] and r['resume12']['frames']>0)
        warm.extend([r['warm12a'],r['warm12b']])
        run=dict(logDigest=pin,durationSeconds=r['end']['completedSeconds'],wakeMs=r['end']['wakeMs'],
                 gestureFps=r['gesture']['fps'],gestureGapMs=r['gesture']['maxFrameMs'],
                 idleGapMs=r['idle12']['maxFrameMs'],pausedFrames=r['paused']['frames'],
                 resumeFps=r['resume12']['fps'])
        transients.extend((len(runs)+1,row['phase'],row['maxFrameMs']) for row in active if (row.get('maxFrameMs') or 0)>100)
        runs.append(run)
    return dict(scope='separate-actor-only-4K-WebView2',matchedScripts=SCRIPTS,runs=runs,
        warm12Median={k:round(median(a[k] for a in warm),3) for k in ('webMiB','webCpuPct','fps')},
        warm12MaxGapMs=max(a['maxFrameMs'] for a in warm),phasesOver100ms=transients,
        longSessionMeasured=False,desktopWorkingSetMeasured=False)
if __name__=='__main__':
    try:
        data=compute()
        print(json.dumps(data,indent=2) if '--json' in sys.argv else
              'OBSERVED 4K actor-only offline data, phases >100 ms '+str(data['phasesOver100ms']))
    except (TypeError,ValueError,OSError,KeyError,IndexError):
        print('REVIEW independent actor lab logs, IDs or phases')
        sys.exit(2)
