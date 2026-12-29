"""Synthetic strict-mode regressions. No product files, processes or locks."""
import contextlib
import io
from pathlib import Path
import runpy
import unittest
from unittest.mock import patch


main = runpy.run_path(str(Path(__file__).with_name('check.py')))['main']
entry = main.__globals__


def literals(*strings):
    return '\0'.join(strings).encode('utf-16-le')


def report(tag):
    return literals('actions-file sha256=', ' ui=desktop-glass orbit='+tag)


def packaged(pair, tag='v3'):
    rows = ('\n'.join(pair + ['Program.cs','OrbitV2.g.cs'])+'\n').encode()
    headers = b'Amadeus.Entry RunIntegrated ' + literals(
        '--verify-experience','--local --desktop --verify --experience')
    if tag=='tray':
        headers += b'TrayCreated'
    else:
        headers += b'ReadyLayer Unfinished RetryMarker BeginRecord' + literals(
            'upgrade.pending','upgrade.committed','upgrade.restored') + report(tag)
    return headers + len(rows).to_bytes(4,'little') + rows


class StrictProfiles(unittest.TestCase):
    def evaluate(self, required='v3', actual='v3', stage='v3', pending=False, receipt_only=False):
        host, actions = report(actual), b'actions'
        pair = [entry['sha'](item) for item in (host,actions)]
        embedded = ['A'*64,'B'*64] if receipt_only else pair
        root = packaged(embedded, required)
        files = {p:b'fixture' for p in entry['COMPONENTS']}
        files.update({
            'Amadeus.exe':root, entry['HOST']:host, entry['ACTIONS']:actions,
            entry['RECEIPT']:'\n'.join(pair).encode(), entry['ORIGINAL_PATH']:b'art',
            'desktop/Program.cs':b'source', 'desktop/build.ps1':b'inert'
        })
        if stage:
            files[entry['ARTIFACT']] = packaged(pair,stage)
        if pending:
            files[entry['PENDING']] = b'request'
        def read(key,*args):
            if key not in files:
                raise ValueError('missing fixture')
            return files[key]
        def stamp(key):
            return (1,2,len(files[key])) if key in files else None
        capture = io.StringIO()
        # Replace even the policy file read. Exercise only the decision paths.
        files['launcher-v1/src/Checks.cs'] = b'        string VerifyBin(){\n        }'
        known = {entry['sha'](root)} if required=='tray' else set()
        with patch.dict(entry,read=read,stamp=stamp,OLD_ROOTS=known,
                        VERIFY=entry['sha'](files['launcher-v1/src/Checks.cs'])), \
             contextlib.redirect_stdout(capture):
            status = main(static_only=True,strict=True)
        return status,capture.getvalue()

    def test_root_controls_strict_exit(self):
        for changes,expected,marker in (
            ({},0,'againstDisk orbit-match'),
            ({'stage':'v2'},0,'againstDisk orbit-conflict'),
            ({'stage':None},0,'UNVERIFIED staging output'),
            ({'required':'tray'},1,'ISSUE root still uses historical'),
            ({'required':'v2'},1,'ISSUE root and installed host'),
            ({'actual':'v2','receipt_only':True},1,'ISSUE root and installed host'),
            ({'actual':'v2','pending':True},0,'awaiting-rebuild'),
            ({'receipt_only':True},0,'pairOrigin local-receipt'),
            ({'actual':'unrecognized'},2,'againstDisk unclassified')
        ):
            with self.subTest(**changes):
                code,output = self.evaluate(**changes)
                self.assertEqual(code,expected,output)
                self.assertIn(marker,output)


if __name__=='__main__':
    unittest.main()
