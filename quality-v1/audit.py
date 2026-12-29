"""Offline, fixed-input, content-free audit of Amadeus native evidence. Python 3.10+."""
import argparse
from collections import Counter
from datetime import datetime
import hashlib
import json
from pathlib import Path
import re
import stat
import struct
import sys

ROOT = Path(__file__).resolve().parents[1]
CACHE = 'desktop/.cache/native-desktop.txt'
OUT = 'integration/test-output/'
HISTORY = ('native-20261227-002508/native-desktop.txt','tide-v3/native-experience.txt',
           'native-20261227-000811/native-desktop.txt','native-20261227-000811/installed-experience.txt',
           'glass-2320/native-experience.txt','native-live-start.txt', 'native-start-2133.txt', 'native-desktop.txt',
           'native-experience.txt', 'native-live-2214.txt', 'native-remount-2220.txt')
FILES = {'host': 'desktop/bin/Amadeus.Desktop.exe','actions':'desktop/bin/Amadeus.Actions.dll',
         'bridge': 'desktop/bridge.js','baked':'desktop/actor-baked.js',
         'layout': 'desktop/NativeLayout.js', 'bundle': 'avatar/kurisu2d/bundle.js',
         'launcher':'Amadeus.exe','integratedLauncher':OUT+'launcher-build/Amadeus.exe',
         'hostLauncher':'desktop/launcher/Amadeus.exe',
         'portableLauncher':'launcher-v1/Amadeus.exe','portableOnly':'launcher-v1/portable/Amadeus.exe'}
HOST_INPUTS = ('Controller','DesktopBar','DesktopChrome','DesktopGlass','DesktopVisibility',
               'NativeChat','NativeDesktop','NativeInteraction','DesktopShortcuts','Stage','Program','Shell',
               'DesktopOrbit','OrbitV2.g','OrbitReview','NativeInvite','DesktopSettings','NativeLayout','NativeExperienceChecks')
PATCH = {'desktop-orbit/orbit-v2/OrbitTheme.cs':'60FF383D1EDBA8A1067C1EA662C0F23673EA9AFFB7AEB91F72B80C856168660F',
         'desktop-orbit/orbit-v2/WallpaperLease.cs':'32A321FB54754761F486B2C3DD34997F6A87A43F084C0D15BE551B73629E7741',
         'integration/orbit-lease-fix.py':'28E7F951278228755CD6E28608AD12040081F7BBC125A66A42A8DC998CCA125C',
         'desktop/OrbitV2.g.cs':'029BE611060A95B8BAD2CAF3081DF8EF0E3DF754FFB84D947775CEB51B73F885'}
DRIFT = ('DriftArt','DriftBar','DriftGuard','DriftLabels','DriftLayout','DriftMotion','DriftTheme','HostCover')
ORBIT = ('OrbitLayout','OrbitMotion','OrbitTheme','OrbitVisual','OrbitWindow','ShellCatalog','WallpaperLease')
ALLOWED = {*FILES.values(), CACHE, OUT+'shell-live.txt', 'desktop/.cache/native-rebuild','Start-Amadeus.cmd',
           *PATCH, *('desktop-orbit/orbit-v3/'+f+'.cs' for f in DRIFT),
           *('desktop-orbit/orbit-v2/'+f+'.cs' for f in ORBIT),
           *(OUT+f for f in HISTORY), *('desktop/'+f+'.cs' for f in HOST_INPUTS)}
TS = r'(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|[+-]\d\d:\d\d))'
STAMP = re.compile('^'+TS+r'(?: (.*))?$')
HEX = r'[0-9A-Fa-f]{64}'
REASONS = set('visible request inactive disposed covered desktop-unavailable invalid-screen '
              'icons-pending icons-retry icons-expired selection input-unavailable probe-error '
              'menu list-unconfirmed window-order window-unknown orbit-layout orbit-inactive '
              'orbit-capture orbit-pointer'.split())


def stamp(value):
    try:
        if value and re.fullmatch(TS, value):
            return datetime.fromisoformat(value.replace('Z', '+00:00'))
    except ValueError:
        pass
    return None


def delta(a, b):
    if a and b and b >= a:
        return round((b-a).total_seconds()*1000, 2)


def fixed(rel):
    if rel not in ALLOWED:
        raise ValueError('not a diagnostic input')
    p = ROOT
    for part in rel.split('/'):
        p /= part
        meta = p.lstat()
        if stat.S_ISLNK(meta.st_mode) or getattr(meta, 'st_file_attributes', 0) & 1024:
            raise OSError('redirect')
    if not stat.S_ISREG(meta.st_mode) or meta.st_nlink != 1:
        raise OSError('not a regular input')
    return p


def read_fixed(rel, limit=8 << 20):
    try:
        p = fixed(rel)
        before = p.stat()
        if before.st_size > limit:
            return None
        with p.open('rb') as f:
            data = f.read(limit+1)
        after = p.stat()
        if (len(data) != before.st_size or before.st_mtime_ns != after.st_mtime_ns
                or before.st_ino != after.st_ino):
            return None
        return data
    except OSError:
        return None


def log(rel):
    data = read_fixed(rel)
    if not data:
        return ''
    # Do not interpret a writer's partial last line.
    return data.rpartition(b'\n')[0].decode('utf-8-sig', errors='replace')


def orbit_mirror():
    """Compare production compilation units including imports, without running the generator."""
    mirror = read_fixed('desktop/OrbitV2.g.cs')
    if not mirror:
        return None
    blocks = mirror.decode('utf-8-sig',errors='replace').replace('\r\n','\n').split('\n// Source: desktop-orbit/orbit-v2/')[2:]
    if len(blocks)!=len(ORBIT):
        return ['format']
    mismatch=[]
    for unit,actual in zip(ORBIT,blocks):
        data=read_fixed('desktop-orbit/orbit-v2/'+unit+'.cs')
        if not data:
            return None
        imports,sep,body=data.decode('utf-8-sig',errors='replace').replace('\r\n','\n').partition('namespace Amadeus.OrbitV2\n{\n')
        lines=['    '+line for line in imports.strip().splitlines()]
        expected=unit+'.cs\n'+sep+'\n'.join(lines)+'\n\n'+body.strip('\n')
        if not sep or actual.rstrip()!=expected.rstrip():
            mismatch.append(unit)
    return mismatch


def drift_mirror():
    """Reconstruct normalized namespaces independently. Never import the generator."""
    data=read_fixed('desktop/OrbitReview.cs')
    if not data:return None
    segment=data.decode('utf-8-sig').replace('\r\n','\n').split('// <orbit-v3-generated>\n')
    if len(segment)!=2 or not segment[1].rstrip().endswith('// </orbit-v3-generated>'):return ['format']
    units=segment[1].split('// </orbit-v3-generated>')[0].split('// Source: desktop-orbit/orbit-v3/')[1:]
    if len(units)!=len(DRIFT):return ['count']
    mismatch=[]
    for unit,copy in zip(DRIFT,units):
        raw=read_fixed('desktop-orbit/orbit-v3/'+unit+'.cs')
        if not raw:return None
        parts=re.split(r'(?m)^namespace Amadeus\.(OrbitV[23])\n\{\n',raw.decode('utf-8-sig').replace('\r\n','\n'))
        imports='\n'.join('    '+s for s in parts[0].splitlines() if s)
        bodies=['namespace Amadeus.'+k+'\n{\n'+imports+'\n\n'+body.rstrip() for k,body in zip(parts[1::2],parts[2::2])]
        if copy.rstrip()!=unit+'.cs\n'+'\n'.join(bodies):mismatch.append(unit)
    return mismatch


def disk():
    result = {}
    for key, rel in FILES.items():
        data = read_fixed(rel, 96 << 20)
        if not data:
            continue
        if key in ('bridge', 'layout'):  # File.ReadAllText -> Digest(UTF8 bytes)
            try:
                data = data.decode('utf-8-sig').encode()
            except UnicodeError:
                continue
        result[key] = hashlib.sha256(data).hexdigest().upper()
        if key == 'bundle':
            result['bytes'] = len(data)
        if key == 'baked':
            result['bakedBytes'] = len(data)
        if key in ('launcher','integratedLauncher','hostLauncher','portableLauncher','portableOnly'):
            result[key+'GUI'] = False
            if len(data) > 64 and data[:2] == b'MZ':
                pe, = struct.unpack_from('<I', data, 60)
                if data[pe:pe+4] == b'PE\0\0' and pe+94 <= len(data):
                    result[key+'GUI'] = struct.unpack_from('<H', data, pe+92)[0] == 2
    try:
        result['pending'] = fixed('desktop/.cache/native-rebuild').exists()
    except FileNotFoundError:
        result['pending'] = False
    except OSError:
        result['pending'] = None
    try:
        edited = fixed(FILES['host']).stat().st_mtime_ns
        result['newerHostInputs'] = [k for k in HOST_INPUTS
                                    if fixed('desktop/'+k+'.cs').stat().st_mtime_ns > edited]
    except OSError:
        result['newerHostInputs'] = None
    result['rootMatches'] = [k for k in ('integratedLauncher','hostLauncher','portableLauncher','portableOnly')
                             if k in result and result[k]==result.get('launcher')]
    cmd = read_fixed('Start-Amadeus.cmd',256*1024)
    if cmd:
        lines=[s.strip().lower() for s in cmd.decode('utf-8-sig',errors='replace').splitlines()]
        result['cmdSHA256'] = hashlib.sha256(cmd).hexdigest().upper()
        result['cmdDailyBranch'] = any(
            line == ') else if "%~1"=="" (' and lines[i+1]==r'start "" "desktop\bin\amadeus.desktop.exe" --local --desktop'
            for i,line in enumerate(lines[:-1]))
        result['cmdWarmBranch'] = r'if exist "desktop\bin\amadeus.desktop.exe" if not exist "desktop\.cache\native-rebuild" goto dispatch' in lines
    result['orbitMirrorDiff'] = orbit_mirror()
    result['orbitPatchVerified'] = result['orbitMirrorDiff']==['OrbitTheme','WallpaperLease'] and all(
        hashlib.sha256(read_fixed(k) or b'').hexdigest().upper()==v for k,v in PATCH.items())
    result['driftMirrorDiff']=drift_mirror()
    return result


def val(s, name, pattern):
    m = re.search(r'(?:^| )'+name+r'=('+pattern+r')(?= |$)', s)
    return m[1] if m else None


def number(s, name):
    v = val(s, name, r'\d{1,18}')
    return int(v) if v else None


def flag(s, name):
    v = val(s, name, 'True|False')
    return None if v is None else v == 'True'


def hashes(s, *names):
    return {key: x.upper() for key in names if (x := val(s, key, HEX))}


def sessions(data):
    rows = []
    for line in data.splitlines():
        m = STAMP.match(line)
        if m and m[2] and m[2].startswith('mode='):
            if rows:
                yield rows
            rows = []
        if rows or (m and m[2] and m[2].startswith('mode=native ')):
            if m:
                rows.append((stamp(m[1]), m[2] or ''))
            elif rows[-1][1] and line.startswith(('managerVisible=', 'progman=', 'style=', 'order=')):
                rows.append((rows[-1][0], line))
    if rows:
        yield rows


def shell_samples(data):
    """Parse independent inspect-desktop.ps1 -Live output. No titles or paths."""
    sample = None
    for line in data.splitlines():
        line = line.strip()
        m = STAMP.match(line)
        if m and not m[2]:
            if sample and 'layer' in sample:
                yield sample
            sample = {'time': m[1], 'windows': {}}
        elif sample is None:
            continue
        elif line.startswith('Project process='):
            sample.update(pid=number(line,'process'), start=val(line,'start',TS),
                          session=number(line,'session'))
        elif line.startswith('Disk exe build='):
            sample.update(host=val(line,'sha256',HEX), build=val(line,'build',TS))
        elif line.startswith('Live project host verified. '):
            sample.update(layer=number(line,'layer'), foreground=flag(line,'foregroundIsDesktop'),
                          visible=flag(line,'visible'), web=flag(line,'webViewVisible'),
                          ordinary=number(line,'topLevelOrdinary'), tools=number(line,'topLevelTools'),
                          enabled=flag(line,'listEnabled'), enum=flag(line,'enum'),
                          alpha=flag(line,'alpha255'),uncloaked=flag(line,'rootUncloaked'))
            for key, field in [('list','WindowFromPointList'), ('app','WindowFromPointApp')]:
                hit = re.search(r' '+field+r'=(\d{1,4})/(\d{1,4})(?:[ .]|$)', line)
                if hit:
                    sample[key] = [int(hit[1]),int(hit[2])]
        elif line.startswith(('Progman hwnd=', 'WorkerW hwnd=', 'SysListView32 hwnd=',
                              'SHELLDLL_DefView hwnd=', 'other-host hwnd=')):
            role = line.split(' ', 1)[0]
            h = number(line,'hwnd')
            if h:
                sample['windows'][h] = (role, number(line, 'parent'))
    if sample and 'layer' in sample:
        yield sample


def assess_sample(s):
    out = {k: v for k, v in s.items() if k not in ('windows', 'host', 'build', 'start')}
    tree = s['windows']
    parent = tree.get(s['layer'], (None,None))[1]
    out['parent'] = parent
    workers = [h for h,(r,p) in tree.items() if r=='WorkerW' and (h==parent or p==parent)]
    out['worker'] = workers[0] if len(workers)==1 else None
    out['icons'] = next((h for h,(r,p) in tree.items() if r=='SysListView32'),None)
    out['grid'] = 'unknown'
    if s.get('foreground') is False:
        out['grid'] = 'non-desktop-foreground'
    elif (s.get('foreground') and s.get('enabled') and s.get('enum')
          and 'list' in s and 'app' in s):
        (lh,n), (ah,m) = s['list'], s['app']
        if n == m == 45 and lh+ah <= n:
            out['grid'] = ('list-only' if lh == n else 'no-list' if not lh else
                           'mixed-local' if lh+ah == n else 'unaccounted')
    return out


def observed_changes(samples):
    out = []
    for older,newer in zip(samples,samples[1:]):
        fields = [k for k in ('layer','parent','worker','icons','foreground','visible','web')
                  if older.get(k) is not None and newer.get(k) is not None and older[k]!=newer[k]]
        if fields:
            out.append(dict(before=older['time'],after=newer['time'],fields=fields))
    return out


def bind(samples, run, mounts, end):
    # No path/time-only joins. PID reuse, a remount in progress and stale
    # archival snapshots must not transfer a window check to another instance.
    evidence = []
    for s in samples:
        t, started, first = stamp(s['time']), stamp(s.get('start')), stamp(run['start'])
        if (run['kind'] != 'daily' or not run['pid'] or s.get('pid') != run['pid']
                or not t or not started or not first or not started <= first <= t
                or (first-started).total_seconds() > 10 or (end and t >= end)
                or not run.get('host') or (s.get('host') or '').upper() != run['host']
                or not stamp(run.get('build')) or stamp(s.get('build')) != stamp(run['build'])):
            continue
        for x in mounts:
            if (x.get('layer') and x['layer']==s['layer'] and x.get('_shown')
                    and x['_shown'] <= t and (not x.get('_until') or t < x['_until'])):
                item = assess_sample(s)
                # A raised orbit intentionally changes native list hit testing.
                # Never pass or fault that interval as a regular Explorer sample.
                before = [v for at,v in x.get('_orbit',()) if at and at<=t]
                if before:
                    item['orbitAtSample']=before[-1]
                    if before[-1]=='active':
                        item['grid']='orbit-active-check-separately'
                evidence.append(item)
                break
    return sorted(evidence,key=lambda s:stamp(s['time']))


def transitions(trace):
    """No inference of a frame from render/heldMs/readyMs or the first visible control."""
    changes, times, restores, alarms = Counter(), [], [], set()
    pending_restores, stale_bars, after_expose, before_pending = [], [], [], []
    stale_at = None
    bars_shown = False
    latest_exposure = None
    last = -1
    parked = False
    pending = None
    opened = False
    expose = {}
    seen = set()
    accepted_restore = False
    covered = False
    was = {}
    for row in trace:
        at = row['ms']
        if at < last:
            alarms.add('monotonic-clock-reset')
            expose.clear()
            latest_exposure = None
            parked = opened = covered = False
            pending = None
            stale_at = None
            bars_shown = False
        last = at
        if 'state' in row:
            changes['layer-'+row['state']] += 1
            if row['state'] in ('held','hidden'):
                covered = False
                changes['interrupted-expose'] += len(expose)
                expose.clear()
                latest_exposure = None
                stale_at = None
                pending = None
            if row['state']=='held' and (row.get('rate')!=0 or row.get('web') is not True):
                alarms.add('invalid-held-frame')
            if row['state']=='render' and (row.get('web') is False or row.get('rate')==0):
                alarms.add('invalid-render-state')
        elif 'reason' in row:
            reason = row['reason']
            changes['desktop-'+reason] += 1
            if row.get('orbit'):
                changes['orbit-'+row['orbit']] += 1
            if reason == 'icons-pending' and pending is None:
                pending = at
                if latest_exposure:
                    before_pending.append(at-latest_exposure[1])
            if reason=='icons-expired' and bars_shown and not row['top'] and not row['dock']:
                stale_at=at
                alarms.add('both-bars-hidden-icons-expired')
            bars_shown=bool(row['top'] and row['dock'])
            if reason in ('covered','inactive','menu','desktop-unavailable'):
                pending = None
                stale_at = None
                # A partial control occlusion need not increment the wallpaper
                # transitionId. Do not pair the next draft with an earlier reveal.
                latest_exposure = None
            card = row.get('card')
            if card == 'parked' and opened:
                parked = True
                accepted_restore = False
            if card in ('open','editing'):
                if parked:
                    changes['card-reopened'] += 1
                parked = False
                opened = True
            if reason=='visible':
                if bars_shown and stale_at is not None:
                    stale_bars.append(at-stale_at)
                    stale_at=None
                if bars_shown and latest_exposure:
                    after_expose.append(at-latest_exposure[1])
                latest_exposure=None
                if row['top'] is False or row['dock'] is False:
                    changes['visible-without-both-bars'] += 1
                elif row['top'] and row['dock'] and pending is not None:
                    changes['pending-to-both-bars'] += 1
                    row['toBothBarsMs'] = at-pending
                    pending = None
                if parked and card == 'closed':
                    alarms.add('card-closed-after-park-check-intent')
                if parked and card == 'parked' and not row.get('settings'):
                    changes['still-parked-on-visible'] += 1
            if card == 'closed':
                opened = parked = False
        else:
            event, seq = row['event'], row['seq']
            changes['qa-'+event] += 1
            if event == 'expose':
                if covered:
                    changes['cover-to-expose'] += 1
                covered = False
                if seq in seen:
                    alarms.add('duplicate-expose')
                    expose.pop(seq,None)
                    latest_exposure = None
                    continue
                seen.add(seq)
                if expose:
                    changes['superseded-expose'] += len(expose)
                    expose.clear()
                expose[seq] = (at,row.get('frames'))
                latest_exposure = (seq, at)
            elif event == 'cover':
                covered = True
                latest_exposure = None
                changes['interrupted-expose'] += len(expose)
                expose.clear()
            elif event == 'frame':
                start = expose.get(seq)
                if not start or start[1] is None or row.get('frames') is None or row['frames']<=start[1]:
                    changes['unpaired-frame'] += 1
                else:
                    times.append(at-start[0])
                    del expose[seq]
            elif event == 'restore':
                paired = parked and not accepted_restore and (not latest_exposure or latest_exposure[0]==seq)
                if latest_exposure and paired:
                    restores.append(at-latest_exposure[1])
                if not paired:
                    changes['unpaired-restore'] += 1
                    continue
                accepted_restore = True
                if pending is not None:
                    pending_restores.append(at-pending)
                if row.get('sameDraft') is False:
                    alarms.add('draft-version-changed')
                if row.get('sameDraft') is True and parked:
                    changes['same-draft'] += 1
                    if row.get('activated') is False:
                        changes['draft-without-focus'] += 1
                    if latest_exposure and row.get('activated') is False:
                        changes['exposed-draft-without-focus'] += 1
                if row.get('activated') is True:
                    alarms.add('restore-activated')
            elif event == 'tree':
                for field in ('parent','worker','icons','desktopForeground'):
                    now = row.get(field)
                    if now is not None:
                        if field in was and was[field] != now:
                            changes['changed-'+field] += 1
                        was[field] = now
    if expose:
        changes['missing-frame'] += len(expose)
    return dict(counts=dict(+changes),frameAckMs=times,restoreMs=restores,
                pendingToRestoreMs=pending_restores,expiredToBothBarsMs=stale_bars,
                exposeToPendingMs=before_pending,exposeToBothBarsMs=after_expose,warnings=sorted(alarms))


def trace_row(line, layer):
    ms = number(line,'monoMs')
    if ms is None:
        return
    if ' desktop reason=' in line:
        return dict(ms=ms,reason=val(line,'reason','|'.join(REASONS)) or 'unknown',
                    top=flag(line,'top'),dock=flag(line,'dock'),entry=flag(line,'entry'),
                    card=val(line,'card','open|editing|closed|parked'), readyMs=number(line,'readyMs'),
                    settings=flag(line,'settings'),invite=flag(line,'invite'),body=flag(line,'body'),
                    orbit=val(line,'orbit','off|active|waiting'))
    state = val(line,'layer','held|render|hidden')
    if state:
        return dict(ms=ms,state=state,rate=number(line,'rate'),web=flag(line,'webVisible'),
                    heldMs=number(line,'heldMs'))
    # CountFrame and LogTiming use different cover and expose sequence numbers.
    event = val(line,'event','cover|expose|frame|restore|tree')
    seq = number(line,'seq')
    handle = number(line,'layer')
    if ' qa event=' in line and event and seq is not None and handle and (not layer or handle == layer):
        row = dict(ms=ms,event=event,seq=seq,handle=handle)
        for k in ('frames','worker','parent','icons'):
            if (n := number(line,k)) is not None:
                row[k] = n
        for k in ('sameDraft','activated','desktopForeground'):
            if (v := flag(line,k)) is not None:
                row[k] = v
        return row


def analyze(rows, installed, samples=(), end=None):
    t0, head = rows[0]
    verify = flag(head,'verify')
    kind = 'daily' if verify is False else 'unclassified'
    r = dict(kind=kind,start=t0.isoformat() if t0 else None,pid=number(head,'process'),
             displays=number(head,'displays'),manager=number(head,'manager'),mounts=[])
    warnings = set()
    x = None
    recover = None
    last = t0
    for t,line in rows[1:]:
        if not t or (last and t<last):
            warnings.add('clock-or-format')
        last = t
        if line.startswith('host=desktop-local '):
            host = val(line,'sha256',HEX)
            if r.get('host') and (host or '').upper() != r['host']:
                warnings.add('identity-changed')
            r.update(build=val(line,'build',TS),host=host.upper() if host else None,
                     muted=val(line,'voice','muted')=='muted')
        elif line.startswith('actions-file '):
            a=(val(line,'sha256',HEX) or '').upper()
            if not a or ('actions' in r and r['actions']!=a):
                warnings.add('identity-changed')
            orbit=val(line,'orbit','v2|v3')
            if 'orbitBuild' in r and orbit!=r['orbitBuild']:warnings.add('identity-changed')
            r.update(actions=a or None,ui=val(line,'ui','desktop-glass'),orbitBuild=orbit)
        elif line.startswith('actor pack='):
            token=val(line,'pack','baked|original')
            digest=(val(line,'snapshot',HEX) or '').upper()
            if not digest or not token or ('actor' in r and r['actor']!=(token,digest)):
                warnings.add('invalid-actor-snapshot')
            r['actor']=(token,digest)
        elif line.startswith('desktop motion='):
            r['motion']=dict(theme=val(line,'motion','orbit-v3/Tide'),seconds=number(line,'referenceSeconds'),
                             dip=number(line,'dip'),reduced=flag(line,'reduced'))
        elif line.startswith('Isolated application-owned'):
            r['kind']='isolated'
            x = {'trace':[]}
            r['mounts'].append(x)
        elif line=='MOUNTED' and verify and r['kind']!='isolated':
            r['kind']='controlled-native'
        elif line.startswith('authenticated loopback '):
            r['mock'] = val(line,'provider','mock')=='mock'
        elif line.startswith('tray=created '):
            r.update(hotkey=flag(line,'hotkey'),managerVisible=flag(line,'managerVisible'))
        elif line.startswith(('recover source=','detached ','shutdown ')):
            if x:
                x['_until'] = t
            if line.startswith('recover '):
                if x and x.get('layer') and number(line,'oldLayer') != x['layer']:
                    warnings.add('recovery-layer-mismatch')
                recover = (t, val(line,'source','shell|renderer|test-recreate-owned-layer') or 'unknown',
                           number(line,'oldLayer'))
            else:
                recover = None
                if line.startswith('detached '):
                    warnings.add('detached')
                else:
                    r['shutdown'] = dict(layerGone=flag(line,'layerGone'),disposed=flag(line,'serviceDisposed'))
                    r['shutdownAt']=t.isoformat() if t else None
            x = None
        elif line.startswith('attached '):
            if x:
                x['_until'] = t
            x = {'_attached':t,'trace':[],'raised':flag(line,'raised')}
            r['mounts'].append(x)
            if recover:
                x.update(recovery=recover[1],oldLayer=recover[2],_since=recover[0])
                recover = None
        elif line.startswith('FAIL '):
            warnings.add('host-reported-failure')
        elif line.startswith('desktop controls stopped safely'):
            warnings.add('controls-stopped')
        elif line.startswith('glass source=local-canvases '):
            if (cost:=number(line,'sampleMs')) is not None:
                r.setdefault('glassSampleMs',[]).append(cost)
        elif line.startswith('glass fallback='):
            warnings.add('glass-fallback')
        elif line == 'PASS isolated native experience' and r['kind']=='isolated':
            r['isolatedCompleted']=True
        elif line=='PASS application switch restores same card and draft without activation' and r['kind']=='isolated':
            r['isolatedDraftAssertion']=True
        elif line.startswith('PASS offscreen Win32 WorkerW sibling swap replay,') and r['kind']=='isolated':
            r['isolatedSwapAssertion']=True
        elif line.startswith('PASS offscreen same-HWND return, controls restored after synthetic uncover ') and r['kind']=='isolated':
            if (elapsed:=number(line,'ms')) is not None:
                r.setdefault('isolatedControlsMs',[]).append(elapsed)
        elif line.startswith('managerVisible=') and number(line,'visibleOrdinary') is not None:
            r.setdefault('ordinarySamples',[]).append(number(line,'visibleOrdinary'))
        elif line.startswith('progman=') and (hit:=val(line,'defViewListHits',r'\d{1,3}/9')):
            r.setdefault('hierarchyHits',[]).append(hit)
        elif x is None:
            continue
        elif line.startswith('injected '):
            injected=hashes(line,'bridge','layout')
            if any(x.get(k) and x.get(k)!=injected.get(k) for k in ('bridge','layout')):
                warnings.add('changed-injection-within-layer')
            x.update(injected)
        elif line.startswith('native session assets='):
            x['sessionAssets']=number(line,'assets')
            x['reused']=flag(line,'reused')
            if len(r['mounts'])>1 and x['reused'] is False:
                warnings.add('session-assets-reopened')
        elif line.startswith('served avatar/kurisu2d/bundle.js '):
            if sha := val(line,'sha256',HEX):
                if x.get('bundle') and (x['bundle']!=sha.upper() or x.get('bytes')!=number(line,'bytes')):
                    warnings.add('changed-bundle-within-layer')
                x.update(bundle=sha.upper(),bytes=number(line,'bytes'))
        elif line.startswith('expected='):
            x.update(dpi=number(line,'dpi'),size=val(line,'expected',r'\d{1,5}x\d{1,5}'),
                     css=val(line,'css',r'\d{1,5}x\d{1,5}'),dpr=val(line,'dpr',r'\d{1,2}(?:\.\d{1,6})?'))
        elif line.startswith('revealed '):
            x.update(_shown=t,shown=t.isoformat() if t else None,layer=number(line,'layer'),
                     covered=flag(line,'covered'), foregroundUnchanged=flag(line,'foregroundUnchanged'),
                     servicePid=number(line,'servicePid'),preview=flag(line,'preview'),
                     attachToRevealMs=delta(x.get('_attached'),t))
            if '_since' in x:
                x['recoverToRevealMs'] = delta(x['_since'],t)
        elif line=='recovered same display':
            x['sameDisplay']=True
        elif line.startswith('desktop controls='):
            controls = {key:flag(line,key) for key in ('top','dock','foldedChat')}
            if all(controls.values()):
                x['threeTogether'] = True
            x['controls'] = controls
        elif line.startswith('monoMs='):
            if ' backgroundSwap ' in line:
                x.setdefault('swap',[]).append(dict(layer=number(line,'layer'),
                    ms=number(line,'monoMs'),preserve=flag(line,'preserve')))
            elif ' orbit=consented scope=session' in line:
                x['orbitConsent']=True
            if row:=trace_row(line,None):
                x['trace'].append(row)
                if row.get('orbit'):
                    x.setdefault('_orbit',[]).append((t,row['orbit']))
    if recover or (x and x.get('_attached') and not x.get('_shown')):
        warnings.add('incomplete-mount')
    if 'shutdown' in r and last:
        end = last
    r['samples'] = [] if warnings & {'identity-changed','clock-or-format'} else bind(samples,r,r['mounts'],end)
    r['sampleChanges'] = observed_changes(r['samples'])
    if any(s.get('ordinary') for s in r['samples']) or any(r.get('ordinarySamples',[])):
        warnings.add('ordinary-window-observed')
    if any(s['grid']=='no-list' for s in r['samples']):
        warnings.add('desktop-no-list-hit')
    if any(s.get('foreground') and (s.get('visible') is False or s.get('web') is False) for s in r['samples']):
        warnings.add('hidden-on-desktop-check-manual-pause')
    if r.get('managerVisible') or any(m.get('preview') for m in r['mounts']):
        warnings.add('unexpected-manager-or-preview')
    if any(m.get('recovery') and not m.get('sameDisplay') for m in r['mounts']):
        warnings.add('recovery-not-confirmed')
    def compare(d,k):
        if d.get(k) is None or installed.get(k) is None:
            return 'unknown'
        return 'match' if d[k]==installed[k] else 'different'
    r['hostVsDisk'] = compare(r,'host')
    r['actionsVsDisk'] = compare(r,'actions')
    for x in r['mounts']:
        if any(s['layer']!=x.get('layer') or s['preserve'] is not True for s in x.get('swap',[])):
            warnings.add('background-swap-not-preserved')
        handles = {row['handle'] for row in x['trace'] if 'handle' in row}
        if r['kind']=='isolated' and len(handles)==1:
            x['layer'] = next(iter(handles))
        if handles - {x.get('layer')}:
            warnings.add('unbound-qa-handle')
            x['trace'] = [row for row in x['trace'] if 'handle' not in row or row['handle']==x.get('layer')]
        x['vsDisk'] = {k:compare(x,k) for k in ('bridge','layout','bundle','bytes')}
        if r.get('actor'):
            token,digest=r['actor']
            if x.get('bundle')!=digest:warnings.add('actor-snapshot-mismatch')
            if token=='baked':
                x['vsDisk'].update(bundle=compare({'baked':x.get('bundle')},'baked'),
                                   bytes=compare({'bakedBytes':x.get('bytes')},'bakedBytes'))
        x.update(transitions(x['trace']))
        if any(row.get('top') and row.get('dock') and row.get('entry')
               and row.get('orbit')!='active' for row in x['trace']):
            x['threeTogether'] = True
        for k in list(x):
            if k.startswith('_'):
                del x[k]
    for k in ('bridge','layout','bundle','servicePid'):
        if len({x[k] for x in r['mounts'] if x.get(k)})>1:
            warnings.add('changed-'+k)
    r['warnings']=sorted(warnings)
    return r


def read_report(history=False):
    installed = disk()
    shell = list(shell_samples(log(OUT+'shell-live.txt')))
    report = {'disk':installed,'sources':{}}
    for path in [CACHE]+([OUT+f for f in HISTORY] if history else []):
        data = log(path)
        raw = list(sessions(data))
        samples = {s['time']:s for s in shell}
        samples.update({s['time']:s for s in shell_samples(data)})
        report['sources'][path] = [analyze(rows,installed,samples.values(),raw[i+1][0][0] if i+1<len(raw) else None)
                                   for i,rows in enumerate(raw)]
    if history:
        report['historicalSamplesUnassigned'] = [assess_sample(s) for s in shell if not s.get('pid')]
    return report


def gaps(report):
    """Minimum evidence for handoff, never a substitute for user observations."""
    missing = []
    d=report['disk']
    if not d.get('launcherGUI') or 'integratedLauncher' not in (d.get('rootMatches') or []):
        missing.append('root-launcher')
    if d.get('pending') is not False or d.get('newerHostInputs')!=[]:
        missing.append('release-inputs-need-review')
    if not d.get('orbitPatchVerified'):
        missing.append('orbit-source-copy')
    if d.get('driftMirrorDiff')!=[]:
        missing.append('drift-source-copy')
    runs = report['sources'][CACHE]
    if not runs or runs[-1]['kind']!='daily':
        return missing+['daily-session']
    r=runs[-1]
    if r.get('shutdown') or r['warnings']:
        missing.append('session-ended-or-warning')
    if r['hostVsDisk']!='match' or not stamp(r.get('build')) or not r.get('pid'):
        missing.append('host-identity')
    if r.get('actionsVsDisk')!='match':
        missing.append('actions-identity')
    if r.get('orbitBuild')!='v3' or (r.get('motion') or {}).get('theme')!='orbit-v3/Tide':
        missing.append('v3-theme')
    if (r.get('actor') or [None])[0]!='baked':
        missing.append('baked-snapshot')
    if not r.get('mock'):
        missing.append('authenticated-mock')
    if not r['mounts']:
        return missing+['mount']
    x=r['mounts'][-1]
    if set(x['vsDisk'].values())!={'match'}:
        missing.append('loaded-assets')
    if not x.get('layer') or x.get('preview') is not False:
        missing.append('native-reveal')
    obs=[s for s in r['samples'] if s.get('layer')==x.get('layer') and stamp(x.get('shown'))
         and stamp(s['time'])>=stamp(x['shown'])]
    foreground=[s for s in obs if s.get('parent') and s.get('worker') and s.get('icons')
                and s.get('visible') and s.get('web') and s.get('alpha') and s.get('uncloaked')
                and s.get('ordinary')==0 and s.get('enum') and s['grid'] in ('list-only','mixed-local')]
    if not foreground:
        missing.append('foreground-native-list-and-window-tree')
    if any(s['grid']=='mixed-local' for s in foreground):
        # The project PID also owns the wallpaper itself. Counts alone cannot
        # tell a legitimate chat button apart from an opaque full-screen layer.
        missing.append('mixed-hits-need-control-attribution')
    if not x.get('threeTogether'):
        missing.append('bars-and-entry')
    n=x['counts']
    if n.get('desktop-icons-expired') and 'both-bars-hidden-icons-expired' in x['warnings']:
        missing.append('bar-continuity')
    if ((set(x['warnings'])-{'both-bars-hidden-icons-expired'}) or not x['frameAckMs'] or len(x['frameAckMs'])!=n.get('qa-expose')
            or n.get('qa-expose')!=n.get('qa-cover') or n.get('cover-to-expose')!=n.get('qa-expose')):
        missing.append('complete-cover-frame-pairs')
    if (not x['restoreMs'] or n.get('exposed-draft-without-focus')!=len(x['restoreMs'])
            or n.get('card-reopened',0)<len(x['restoreMs'])):
        missing.append('card-draft-return')
    return missing


def summary(report):
    d = report['disk']
    print('只读日志快照，不探测进程存活，不代表验收通过。')
    print('根 EXE GUI 子系统',d.get('launcherGUI','未知'),'待重建',d.get('pending'),'宿主 SHA-256',d.get('host','未知'))
    print('根 EXE 同摘要候选',d.get('rootMatches'),'时间晚于宿主的抽查源码',d.get('newerHostInputs'))
    print('根 CMD 日常参数分支',d.get('cmdDailyBranch'),'无待更新标记沿用原宿主分支',d.get('cmdWarmBranch'))
    print('V2 差异',d.get('orbitMirrorDiff'),'已审补丁吻合',d.get('orbitPatchVerified'),'V3 差异',d.get('driftMirrorDiff'))
    for src, runs in report['sources'].items():
        if not runs:
            print(src,'无完整记录或读取时变化，请稍后再查')
        for r in runs:
            print(src,r['kind'],r['start'],'PID',r['pid'],'宿主对磁盘',r['hostVsDisk'],'Actions 对磁盘',r.get('actionsVsDisk'),
                  'mock',r.get('mock','未知'),'独立核对',len(r['samples']),r['warnings'])
            print('  环绕',r.get('orbitBuild'),r.get('motion'),'人物包',(r.get('actor') or ['未知'])[0],
                  '退出时间',r.get('shutdownAt','未记录'))
            for x in r['mounts']:
                print('  层',x.get('layer','未知'),'重挂至 reveal (ms)',x.get('recoverToRevealMs','—'),
                      '遮挡',x.get('covered','未知'),'前台未变',x.get('foregroundUnchanged','未知'),
                      '资源',x['vsDisk'])
                print('  最近一次 controls 记录', x.get('controls','未知'),x['counts'],'首帧回执 (ms)',x['frameAckMs'] or '未知',
                      '卡片恢复 (ms)',x['restoreMs'] or '未知','草稿版本一致',x['counts'].get('same-draft','未知'),x['warnings'])
                if x.get('swap'):
                    print('  背景层原位恢复',x['swap'])
                print('  揭层事件到两栏 (ms)',x['exposeToBothBarsMs'],'过期到两栏 (ms)',x['expiredToBothBarsMs'],
                      '等待图标到卡片 (ms)',x['pendingToRestoreMs'])
            for s in r['samples']:
                print('  独立样本',s['time'],'层',s['layer'],'父',s['parent'],'WorkerW',s['worker'],
                      '普通窗',s.get('ordinary'),'命中',s['grid'],s.get('list'))
            if r['sampleChanges']:
                print('  独立样本间变化',r['sampleChanges'])
            if r.get('glassSampleMs'):
                print('  本地画布采样 (ms)',r['glassSampleMs'])


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('--history',action='store_true',help='also show independent archived runs')
    cli.add_argument('--json',action='store_true',help='emit allowlisted fields only')
    cli.add_argument('--strict',action='store_true',help='exit 1 on missing minimum evidence')
    args = cli.parse_args()
    result = read_report(args.history)
    result['dailyGaps'] = gaps(result)
    if args.json:
        print(json.dumps(result, indent=2,ensure_ascii=True))
    else:
        summary(result)
        print('待补证据（最新日常层，普通桌面模式）',result['dailyGaps'])
    sys.exit(int(args.strict and bool(result['dailyGaps'])))
