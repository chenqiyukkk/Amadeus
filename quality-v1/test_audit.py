"""Synthetic, content-free regression tests for the offline evidence parser."""
from pathlib import Path
import json
import sys
import unittest
sys.path.insert(0,str(Path(__file__).resolve().parent))
import audit as q
import integrated

H = 'A'*64
T = '2026-12-26T20:10:00.0000000+08:00'
BUILD = '2026-12-26T12:09:00.0000000Z'
HEADER = f'mode=native verify=False displays=2 process=81 manager=5'
HOST = f'host=desktop-local build={BUILD} sha256={H} chat=NativeChat voice=muted'
MOUNT = ['attached raised=True',f'injected bridge={H} layout={H}',
         f'served avatar/kurisu2d/bundle.js bytes=153 sha256={H}',
         'revealed alpha=255 covered=True preview=False layer=10 servicePid=91 foregroundUnchanged=False']
TRACE = [
    'monoMs=5 desktop reason=request top=True dock=True entry=False card=editing',
    'monoMs=8 layer=held rate=0 webVisible=True',
    'monoMs=9 qa event=cover seq=2 layer=10',
    'monoMs=12 desktop reason=covered top=False dock=False entry=False card=parked',
    'monoMs=198 layer=render rate=12 webVisible=True heldMs=190',
    'monoMs=199 qa event=expose seq=3 layer=10 frames=37',
    'monoMs=207 qa event=restore seq=3 layer=10 sameDraft=True activated=False',
    'monoMs=218 desktop reason=visible top=True dock=True entry=False card=open settings=False readyMs=30',
    'monoMs=239 qa event=frame seq=3 layer=10 frames=38',
]
DAILY = [HEADER,HOST]+MOUNT
DISK = {'host':H,'actions':H,'bridge':H,'layout':H,'bundle':H,'bytes':153}
SAMPLE = f"""2026-12-26T20:10:10.2000000+08:00
Progman hwnd=99 owner=shell parent=0
  SysListView32 hwnd=300 owner=shell parent=299
  other-host hwnd=10 owner=other parent=99
  WorkerW hwnd=31 owner=shell parent=99
Project process=81 session=2 start=2026-12-26T20:09:59.4000000+08:00
Live project host verified. Progman[DefView>Amadeus>WorkerW] layer=10 visible=True webViewVisible=True alpha255=True rootUncloaked=True listEnabled=True foregroundIsDesktop=True enum=True topLevelOrdinary=0 topLevelTools=2 WindowFromPointList=42/45 WindowFromPointApp=3/45. No input or pixels collected.
Disk exe build=2026-12-26T20:09:00.0000000+08:00 sha256={H}
"""


def parsed(lines, shell='', disk=DISK):
    raw='\n'.join(T.replace('10:00.',f'10:{i:02d}.')+' '+line for i,line in enumerate(lines))
    return q.analyze(next(q.sessions(raw)),disk,list(q.shell_samples(shell)))


class Evidence(unittest.TestCase):
    def test_controls_can_reuse_a_stale_exposure_sequence(self):
        rows=TRACE+[
            'monoMs=60000 desktop reason=covered top=False dock=False entry=False card=parked',
            'monoMs=70000 desktop reason=icons-pending top=False dock=False entry=False card=parked',
            'monoMs=70045 qa event=restore seq=3 layer=10 sameDraft=True activated=False',
            'monoMs=70063 desktop reason=visible top=True dock=True entry=False card=open',
            'monoMs=72000 desktop reason=icons-expired top=False dock=False entry=False card=parked',
            'monoMs=72129 desktop reason=visible top=True dock=True entry=False card=open']
        x=parsed(DAILY+rows)['mounts'][0]
        self.assertEqual(x['restoreMs'],[8])
        self.assertEqual(x['pendingToRestoreMs'],[45])
        self.assertEqual(x['expiredToBothBarsMs'],[129])
        self.assertIn('both-bars-hidden-icons-expired',x['warnings'])
        self.assertEqual(x['counts']['draft-without-focus'],2)
        self.assertEqual(x['counts']['exposed-draft-without-focus'],1)

    def test_witness_needs_run_interval_pid_and_layer(self):
        run=parsed(DAILY+['shutdown layerGone=True serviceDisposed=True'])
        end=q.stamp(T.replace('10:00.', '10:06.'))
        times=[(end,'shutdown layerGone=True')]
        line=(T.replace('10:00.', '10:05.')+' projectPid=81 Live project host verified. '
              'Progman[DefView>Amadeus>WorkerW] layer=10 visible=True webViewVisible=True '
              'alpha255=True rootUncloaked=True listEnabled=True enum=True foregroundIsDesktop=True '
              'topLevelOrdinary=0 WindowFromPointList=45/45 WindowFromPointApp=0/45.')
        self.assertTrue(integrated.witness(line,run,times)[0]['desktopListEvidence'])
        for before,after in [('10:05.','10:04.'),('10:05.','10:06.'),('Pid=81','Pid=82'),('layer=10','layer=100')]:
            self.assertEqual(integrated.witness(line.replace(before,after),run,times),[])
        for marker in ['alpha255','visible','webViewVisible','listEnabled','foregroundIsDesktop']:
            self.assertFalse(integrated.witness(line.replace(marker+'=True',marker+'=False'),run,times)[0]['desktopListEvidence'])

    def test_no_raw_content_and_no_external_file(self):
        injected='PRIVATE_SENTINEL'
        rows=DAILY+['FAIL '+injected,'monoMs=50 desktop reason='+injected+' top=True',
                    'detached '+injected, 'mode=native verify=False displays=2 process=7']
        shell=SAMPLE.replace('collected.', 'collected. '+injected)
        self.assertNotIn(injected,json.dumps(parsed(rows,shell)))
        with self.assertRaises(ValueError):
            q.fixed('../unsafe')
        with self.assertRaises(ValueError):
            q.fixed('desktop/.local/profile.sqlite3')

    def test_historical_not_assigned_by_layer_or_timestamp_only(self):
        for bad in (SAMPLE.replace('process=81','process=82'),SAMPLE.replace('layer=10','layer=12'),
                    SAMPLE.replace('09:59.400','09:01.400'), SAMPLE.replace('20:09:00','20:09:05'),
                    SAMPLE.replace('sha256='+H,'sha256='+'0'*64),SAMPLE.replace('Project process','Legacy process')):
            self.assertFalse(parsed(DAILY,bad)['samples'])
        self.assertFalse(parsed(DAILY+['shutdown managerVisible=False layerGone=True serviceDisposed=True'],SAMPLE)['samples'])

    def test_offscreen_and_daily_do_not_merge(self):
        rows=[HEADER.replace('False','True'),HOST,'Isolated application-owned Win32 parent.']+TRACE
        result=parsed(rows,SAMPLE)
        self.assertEqual(result['kind'],'isolated')
        self.assertEqual(result['samples'],[])
        self.assertEqual(result['mounts'][0]['frameAckMs'],[40])
        self.assertEqual(result['mounts'][0]['restoreMs'],[8])
        self.assertNotIn('isolatedCompleted',result)
        verified=parsed([rows[0],HOST]+MOUNT+['MOUNTED'],SAMPLE)
        self.assertEqual(verified['kind'],'controlled-native')
        self.assertFalse(verified['samples'])

    def test_daily_identity_and_disk_change_are_independent(self):
        run=parsed(DAILY,SAMPLE,dict(DISK,bundle='B'*64,host='C'*64))
        self.assertEqual(run['hostVsDisk'],'different')
        self.assertEqual(run['mounts'][0]['vsDisk']['bundle'],'different')
        self.assertEqual(run['samples'][0]['grid'],'mixed-local')
        self.assertFalse(run['warnings'])

    def test_samples_foreground_and_parent_changes(self):
        other=(SAMPLE.replace('10:10.200','10:12.200').replace('parent=99','parent=77')
               .replace('hwnd=31','hwnd=22').replace('foregroundIsDesktop=True','foregroundIsDesktop=False')
               .replace('42/45','0/45').replace('3/45','0/45').replace('Ordinary=0','Ordinary=1'))
        result=parsed(DAILY,SAMPLE+other)
        self.assertEqual(result['sampleChanges'][0]['fields'],['parent','worker','foreground'])
        self.assertEqual(result['samples'][1]['grid'],'non-desktop-foreground')
        self.assertEqual(result['warnings'],['ordinary-window-observed'])
        self.assertIn('desktop-no-list-hit',parsed(DAILY,SAMPLE.replace('42/45','0/45'))['warnings'])

    def test_pre_reveal_qa_buffer_and_separate_remount(self):
        data=DAILY[:-1]+TRACE[:3]+DAILY[-1:]+TRACE[3:-1]+['recover source=shell oldLayer=10']
        new=MOUNT.copy()
        new[2]=new[2].replace(H,'B'*64)
        new[-1]=new[-1].replace('layer=10','layer=11')
        r=parsed(data+new+['recovered same display',TRACE[-1]])
        self.assertIn('changed-bundle',r['warnings'])
        self.assertIn('unbound-qa-handle',r['warnings'])
        a,b=r['mounts']
        self.assertEqual(a['counts']['qa-cover'],1)
        self.assertEqual(a['counts']['missing-frame'],1)
        self.assertEqual(b['recoverToRevealMs'],4000)
        self.assertFalse(a['frameAckMs']+b['frameAckMs'])

    def test_orbit_raised_and_return_to_native_are_separate(self):
        row=' desktop reason=visible top=True dock=True entry=True card=closed orbit='
        cycle=DAILY+['monoMs=17'+row+'active','monoMs=37'+row+'off']
        raised=SAMPLE.replace('10:10.200','10:06.500').replace('42/45','0/45').replace('3/45','45/45')
        r=parsed(cycle,raised+SAMPLE)
        self.assertEqual([x['grid'] for x in r['samples']],['orbit-active-check-separately','mixed-local'])
        self.assertFalse(r['warnings'])
        self.assertNotIn('threeTogether',parsed(cycle[:-1],raised)['mounts'][0])

    def test_real_timing_is_not_the_hold_or_ready_timer(self):
        x=parsed(DAILY+TRACE)['mounts'][0]
        self.assertEqual(x['frameAckMs'],[40])
        self.assertEqual(x['counts']['card-reopened'],1)
        self.assertEqual(x['counts']['same-draft'],1)
        self.assertEqual(x['restoreMs'],[8])
        self.assertFalse(parsed(DAILY+TRACE[:-1])['mounts'][0]['frameAckMs'])

    def test_invalid_first_frames(self):
        for bad in ('seq=4 layer=10 frames=38','seq=3 layer=10 frames=37','seq=3 layer=10 frames=0',
                    'seq=3 layer=11 frames=38','seq=3 layer=10'):
            trace=TRACE[:-1]+['monoMs=239 qa event=frame '+bad]
            self.assertFalse(parsed(DAILY+trace)['mounts'][0]['frameAckMs'])
        for interruption in ('monoMs=222 qa event=cover seq=4 layer=10','monoMs=1 layer=render rate=12 webVisible=True',
                             'monoMs=223 layer=hidden rate=0 webVisible=False'):
            self.assertFalse(parsed(DAILY+TRACE[:-1]+[interruption,TRACE[-1]])['mounts'][0]['frameAckMs'])

    def test_card_missing_and_failed_hold(self):
        trace=TRACE.copy()
        trace[1]=trace[1].replace('True','False')
        trace[6]=trace[6].replace('sameDraft=True activated=False','sameDraft=False activated=True')
        trace[7]=trace[7].replace('dock=True','dock=False').replace('card=open','card=parked')
        x=parsed(DAILY+trace)['mounts'][0]
        self.assertEqual(x['counts']['visible-without-both-bars'],1)
        self.assertEqual(x['counts']['still-parked-on-visible'],1)
        self.assertEqual(x['warnings'],['draft-version-changed','invalid-held-frame','restore-activated'])

    def test_missing_log_does_not_upgrade_legacy(self):
        self.assertFalse(list(q.sessions('')))
        self.assertFalse(list(q.sessions(T+' tray=created')))
        r=parsed([HEADER]+MOUNT,SAMPLE)
        self.assertEqual(r['hostVsDisk'],'unknown')
        self.assertFalse(r['samples'])
        self.assertIn('incomplete-mount',parsed(DAILY+['recover source=shell oldLayer=10'])['warnings'])
        self.assertEqual(len(list(q.sessions(T+' '+HEADER+'\n'+T+' '+HEADER))),2)

    def test_mixed_evidence_conflict(self):
        bad=parsed(DAILY+[HOST.replace(H,'B'*64),HOST],SAMPLE)
        self.assertFalse(bad['samples'])
        self.assertIn('identity-changed',bad['warnings'])

    def test_no_settings_false_alarm(self):
        r=parsed(DAILY+TRACE[:5]+['monoMs=210 desktop reason=visible top=True dock=True entry=False card=parked settings=True'])
        self.assertNotIn('still-parked-on-visible',r['mounts'][0]['counts'])

    def test_same_url_different_asset(self):
        disk=dict(DISK,baked='C'*64,bakedBytes=150)
        rows=DAILY+['actor pack=baked snapshot='+'C'*64]
        self.assertIn('actor-snapshot-mismatch',parsed(rows,disk=disk)['warnings'])
        rows[4]=rows[4].replace(H,'C'*64).replace('153','150')
        result=parsed(rows,disk=disk)
        self.assertEqual(result['warnings'],[])
        self.assertEqual(set(result['mounts'][0]['vsDisk'].values()),{'match'})
        self.assertEqual(parsed(rows,disk=DISK)['mounts'][0]['vsDisk']['bundle'],'unknown')

    def test_theme_change_and_shutdown(self):
        rows=DAILY+['actions-file sha256='+H+' orbit=v'+str(i) for i in (2,3)]+['shutdown layerGone=True serviceDisposed=True']
        result=parsed(rows)
        self.assertIn('identity-changed',result['warnings'])
        self.assertEqual(result['orbitBuild'],'v3')
        self.assertTrue(q.stamp(result['shutdownAt']))

    def test_latest_layer_only(self):
        disk=dict(DISK,launcherGUI=True,rootMatches=['integratedLauncher'],pending=False,newerHostInputs=[],
                  orbitPatchVerified=True,driftMirrorDiff=[],baked=H,bakedBytes=153)
        rows=DAILY+['actions-file sha256='+H+' orbit=v3','actor pack=baked snapshot='+H,
                    'desktop motion=orbit-v3/Tide referenceSeconds=132 dip=68 reduced=False',
                    'authenticated loopback provider=mock','desktop controls=True top=True dock=True foldedChat=True']+TRACE
        report=dict(disk=disk,sources={q.CACHE:[parsed(rows,SAMPLE,disk)]})
        self.assertEqual(q.gaps(report),['mixed-hits-need-control-attribution'])
        clear=SAMPLE.replace('42/45','45/45').replace('3/45','0/45')
        report['sources'][q.CACHE]=[parsed(rows,clear,disk)]
        self.assertEqual(q.gaps(report),[])
        report['sources'][q.CACHE]=[parsed(rows+['recover source=shell oldLayer=10']+MOUNT+
                                        ['recovered same display'],SAMPLE,disk)]
        self.assertEqual(q.gaps(report),['foreground-native-list-and-window-tree','bars-and-entry',
                                          'complete-cover-frame-pairs','card-draft-return'])

    def test_missing_source_not_pass(self):
        self.assertIn('daily-session',q.gaps(dict(disk={},sources={q.CACHE:[]})))

    def test_actions_and_same_layer_resources(self):
        action='actions-file sha256='+H+' ui=desktop-glass orbit=v2'
        r=parsed(DAILY+[action,MOUNT[1].replace(H,'D'*64),MOUNT[2].replace(H,'B'*64)])
        self.assertEqual(r['actionsVsDisk'],'match')
        self.assertIn('changed-bundle-within-layer',r['warnings'])
        self.assertIn('changed-injection-within-layer',r['warnings'])
        self.assertEqual(parsed(DAILY)['actionsVsDisk'],'unknown')
        self.assertIn('identity-changed',parsed(DAILY+[action,action.replace(H,'D'*64)])['warnings'])
        self.assertEqual(parsed(DAILY+[action],disk=dict(DISK,actions='B'*64))['actionsVsDisk'],'different')

    def test_incomplete_or_inconsistent_grid_is_not_a_pass(self):
        for grid in (SAMPLE.replace('/45','/50'),SAMPLE.replace('42/45','44/45'),
                     SAMPLE.replace('listEnabled=True','listEnabled=False')):
            self.assertEqual(parsed(DAILY,grid)['samples'][0]['grid'],'unknown')

    def test_daily_marker_not_enough(self):
        rows=DAILY+['recover source=shell oldLayer=10']+MOUNT+['recovered same display',
                   'native session assets=5 reused=False source=project-only']
        r=parsed(rows)
        self.assertIn('session-assets-reopened',r['warnings'])
        report=dict(disk=dict(DISK,launcherGUI=True,rootMatches=['hostLauncher']),sources={q.CACHE:[r]})
        self.assertIn('actions-identity',q.gaps(report))
        self.assertIn('root-launcher',q.gaps(report))

    def test_unknown_focus_and_wrong_order_are_not_proof(self):
        def missing(trace, sample=SAMPLE):
            r=parsed(DAILY+trace,sample)
            return q.gaps(dict(disk=DISK,sources={q.CACHE:[r]}))
        for token in (' activated=False',' sameDraft=True'):
            trace=[s.replace(token,'') for s in TRACE]
            self.assertIn('card-draft-return',missing(trace))
        trace=[line for line in TRACE if 'event=cover' not in line]
        trace.append('monoMs=255 qa event=cover seq=4 layer=10')
        self.assertIn('complete-cover-frame-pairs',missing(trace))
        self.assertIn('foreground-native-list-and-window-tree',
                      missing(TRACE,SAMPLE.replace('rootUncloaked=True','rootUncloaked=False')))

    def test_swap_preservation_is_separate_from_remount(self):
        swap='monoMs=52 backgroundSwap preserve=True layer=10'
        r=parsed(DAILY+[swap])
        self.assertTrue(r['mounts'][0]['swap'][0]['preserve'])
        self.assertNotIn('recoverToRevealMs',r['mounts'][0])
        for wrong in (swap.replace('True','False'),swap.replace('layer=10','layer=12')):
            self.assertIn('background-swap-not-preserved',parsed(DAILY+[wrong])['warnings'])

    def test_repeated_and_wrong_restores_not_counted(self):
        repeated=parsed(DAILY+TRACE[:7]+TRACE[6:])['mounts'][0]
        self.assertEqual(repeated['counts']['same-draft'],1)
        bad=TRACE.copy()
        bad[6]=bad[6].replace('seq=3','seq=1')
        self.assertFalse(parsed(DAILY+bad)['mounts'][0]['restoreMs'])


if __name__ == '__main__':
    unittest.main(verbosity=2)
