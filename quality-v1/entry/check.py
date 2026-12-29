"""Read-only review of launcher-v1. Never run the candidate, host, or updater."""
import hashlib
import os
from pathlib import Path
import re
import stat
import subprocess
import sys
import tempfile

HERE = Path(__file__).absolute().parent
ROOT = HERE.parents[1]
CHECKS = '468D87FD7BBF35A9CA33ACC3266BE41B5DC7FF3B0BFEEF863D3D813B98898CA7'
TRANSACTION = '610E4C869E5BD50C2D51CFB849E676EE25AFF7849C515B5A91496720ABFB3AB7'
FIXTURE = '26B988CB32F95F3924E037555F08E6D4A66E908CF9DF05EDEC3BF28DE5E34E53'
ADAPTER = 'F8171BF92ED128D3270A3B603857C4315F7A10BD8AC7006AA8FDE7F01BDA0F08'
PRODUCT_ART = '29EF264636662B045D9662567C7BA91F4C1DB07AF6FD775E2591452BA99499D9'
ORIGINAL = '281DEDA7741D929C926DB58B8FFD2A857C2AA9C2370415299BBC63C592821E4C'
BAKED = '4F18371A30030AD0511A4FDAE7C0B681573520A6D8A43B9BFF4C72C4363F0A28'
OLD_ROOTS = {'2DDE540C9D4F8B6B48AE8F9B307DD82941593B4919FCB44354EAB439AD9E5F2C',
             'F82AC3C189EE425995AF97C1989E3051DB03B9C14500CABA065C447C510306A2'}
VERIFY = '16D86F35236138BFD963E8FA01904F9351586E88891CAF5F5DBD96D3DB98D355'
OLD_HOST = 'B603CB9E1BEEA2EC9EFD16B9233BC74AAF9D08DDAB646008B6D46A20E2BF5B82'
HOST = 'desktop/bin/Amadeus.Desktop.exe'
ACTIONS = 'desktop/bin/Amadeus.Actions.dll'
RECEIPT = 'desktop/bin/Amadeus.build'
PENDING = 'desktop/.cache/native-rebuild'
ARTIFACT = 'integration/test-output/launcher-build/Amadeus.exe'
ORIGINAL_PATH = 'avatar/kurisu2d/bundle.js'
BAKED_PATH = 'desktop/actor-baked.js'
COMPONENTS = (HOST, ACTIONS, 'desktop/bin/WebView2Loader.dll',
              'desktop/bin/Microsoft.Web.WebView2.Core.dll',
              'desktop/bin/Microsoft.Web.WebView2.WinForms.dll')


def stamp(rel):
    p = ROOT
    try:
        for part in rel.split('/'):
            p /= part
            st = p.lstat()
            if stat.S_ISLNK(st.st_mode) or getattr(st, 'st_file_attributes', 0) & 1024:
                raise ValueError('redirect')
    except FileNotFoundError:
        return None
    if not stat.S_ISREG(st.st_mode) or st.st_nlink != 1:
        raise ValueError('unsafe input')
    return st.st_ino, st.st_mtime_ns, st.st_size


def read(rel, limit=16_777_216):
    before = stamp(rel)
    if before is None or before[-1] > limit:
        raise ValueError('missing or oversized input')
    with (ROOT/rel).open('rb') as stream:
        data = stream.read(limit+1)
    if len(data) != before[-1] or stamp(rel) != before:
        raise ValueError('input changed')
    return data


def sha(data):
    return hashlib.sha256(data).hexdigest().upper()


def method(src, signature):
    start = src.index('        ' + signature)
    stop = src.index('\n        }', start) + len('\n        }')
    return src[start:stop]


# Insert only audited version-specific methods. Stub build, service and WebView
# checks, so the synthetic process uses no named locks, profiles or user data.
PRELUDE = r'''
using System;
using System.IO;
using System.Linq;
using System.Reflection;
namespace Isolated {
    sealed class Problem : Exception {
        internal readonly int Code;
        internal Problem(int code, string message) : base(message) { Code = code; }
    }
    sealed class Project {
        const string Bin = @"desktop\bin", Cache = @"desktop\.cache";
        const string Pending = Cache + @"\native-rebuild", Report = Cache + @"\native-desktop.txt";
        readonly string root;
        readonly string[] release;
        bool UpdateNeeded;
        static readonly string[] Components = { "App", "Actions", "Loader", "Forms", "Core" };
        static readonly string[] Resources = { @"avatar\kurisu2d\bundle.js", @"desktop\bridge.js" };
'''
HARNESS = r'''
        string unfinished;
        string Unfinished() { return unfinished; }
        void CheckInputs() { throw new Problem(6, "mock missing inputs"); }
        void VerifyBin(string dir, bool fresh) { }
        void ServiceCheck() { }
        static int stage = 0;
        static void Need(bool value) { ++stage; if (!value) throw new Exception(); }
        static int Main() {
            try {
                var p = new Project();
                Need(p.root.TrimEnd('\\') == Path.GetFullPath(".").TrimEnd('\\'));
                foreach (var file in Resources.Concat(Components.Select(n => Bin + @"\" + n))) {
                    Directory.CreateDirectory(Path.GetDirectoryName(p.At(file)));
                    File.WriteAllText(p.At(file), "fixture");
                }
                File.WriteAllText(p.At(@"desktop\Program.cs"), "synthetic version one");
                File.WriteAllText(p.At(@"desktop\build.ps1"), "# inert");
                p.Inspect(); Need(!p.UpdateNeeded);
                File.WriteAllText(p.At(@"desktop\Program.cs"), "synthetic version two");
                p.Inspect(); Need(!p.UpdateNeeded);
                File.WriteAllText(p.At(@"avatar\kurisu2d\bundle.js"), "fixture changed");
                p.Inspect(); Need(!p.UpdateNeeded);
                Directory.CreateDirectory(p.At(Cache));
                File.WriteAllText(p.At(Pending), "fixture");
                try { p.Inspect(); return 90; }
                catch (Problem e) { Need(e.Code == (p.release.Length == 2 ? 4 : 6) && p.UpdateNeeded); }
                File.Delete(p.At(Pending));
                p.unfinished="synthetic";
                try { p.Inspect(); return 89; }
                catch (Problem e) { Need(e.Code == 6); }
                return 0;
            } catch (Problem e) { return e.Code; }
              catch { return 91 + stage; }
        }
    }
}
'''


def reviewed_source(checks):
    # Only exercise path selection. Deliberately exclude the production OS /
    # Framework prerequisite probe (including Registry.GetValue).
    ctor = method(checks, 'internal Project()')
    start = ctor.index('            var folder = new DirectoryInfo(')
    paths = '        internal Project()\n        {\n' + ctor[start:]
    policy = paths + '\n' + '\n'.join(method(checks, sig) for sig in (
        'static Problem UnsafePath()', 'internal string At(',
        'bool Exists(', 'bool Present(', 'void Require(', 'internal void Inspect()'))
    if sha(policy.encode()) != CHECKS:
        print('REVIEW changed source policy, no compilation attempted')
        raise ValueError('unreviewed source')
    return PRELUDE + policy + HARNESS


def transaction_source(updater, launcher):
    code = '\n'.join(method(updater, s) for s in (
        'static string TextDigest(', 'string Unfinished()', 'void ReadRecord()', 'void RetryMarker()',
        'void Swap()', 'void Restore()', 'bool Recover()', 'void Commit()', 'internal void Update(',
        'internal void RollBackAfterExit()', 'internal void Cleanup()'))
    code += '\n' + method(launcher,'string ReadyLayer(') + '\n' + method(launcher,'void StartDesktop()')
    fixture = read('quality-v1/entry/RecoveryFixture.cs').decode('utf-8-sig').replace('\r\n', '\n')
    if sha(code.encode()) != TRANSACTION or sha(fixture.encode()) != FIXTURE:
        print('REVIEW changed transaction or fakes, no compilation attempted')
        raise ValueError('unreviewed transaction')
    # Replay only the three reviewed string replacements. Never dot-source
    # PowerShell or include the integrated Main, diagnostics or child runner.
    adapter = read('integration/launcher-next/Sync-Launcher.ps1').decode('utf-8-sig').replace('\r\n','\n')
    product = read('integration/ProductEntry.cs').decode('utf-8-sig').replace('\r\n','\n')
    art = product[product.index('        const string OriginalStamp'):
                  product.index('        static string DiagnosticCommand')]
    if sha(adapter.encode()) != ADAPTER or sha(art.encode()) != PRODUCT_ART:
        print('REVIEW changed integration adapter or baked-art methods, no compilation attempted')
        raise ValueError('unreviewed integration')
    integrated = code
    for previous, current in (
        ('" ui=desktop-glass orbit=v2") return null;', '" ui=desktop-glass orbit=v3") return null;'),
        ('using (var art = File.OpenRead(At(Scene))) {',
         'using (var art = File.OpenRead(At(Scene)))\n                using (var baked = LockBaked(art)) {'),
        ('string bundle = "served avatar/kurisu2d/bundle.js bytes=" + art.Length + " sha256=" + Digest(At(Scene));',
         'string bundle = ExpectedBundle(baked ?? art);')
    ):
        if integrated.count(previous) != 1:
            raise ValueError('adapter no longer applicable')
        integrated = integrated.replace(previous,current)
    both = '#if INTEGRATED\n' + art + integrated + '\n#else\n' + code + '\n#endif'
    return fixture.replace('// INSERT_REVIEWED_METHODS', both)


def probe(tmp, src, transaction, report_integrity=False):
    (tmp / 'probe.cs').write_text(src, encoding='utf-8')
    env = dict(SystemRoot=os.environ['SystemRoot'], TEMP=str(tmp), TMP=str(tmp),
               USERPROFILE=str(tmp), LOCALAPPDATA=str(tmp), APPDATA=str(tmp))

    def run(cwd, expected, *args):
        p = subprocess.run(args, cwd=cwd, env=env, timeout=15, capture_output=True,
                           stdin=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)
        if p.returncode != expected and not (args[0] == tmp/'Transaction.exe' and p.returncode == 1):
            print('FAIL isolated probe', p.returncode, re.findall(rb'CS[0-9]+', p.stdout)[:4])
            raise ValueError('unexpected result')
        return p.stdout

    csc = Path(env['SystemRoot']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    for name, data in (('Project', 'A\nB\nProgram.cs\n'), ('Portable', 'A\nB\n')):
        (tmp / 'release.txt').write_text(data, encoding='ascii')
        run(tmp, 0, csc, '/nologo', '/noconfig', '/codepage:65001', '/platform:x64',
            '/r:System.dll,System.Core.dll', '/resource:release.txt,Release.txt',
            '/out:' + name + '.exe', 'probe.cs')
    for layout, marker, local, expected in (
        ('launcher-v1', False, False, 4), ('launcher-v1', True, False, 0),
        ('launcher-v1', True, True, 0), ('portable', False, True, 0)
    ):
        base = tmp / ('case-' + layout + str(int(marker)) + str(int(local)))
        folder = base / layout
        folder.mkdir(parents=True)
        kind = 'Portable.exe' if layout == 'portable' else 'Project.exe'
        (folder / 'Probe.exe').write_bytes((tmp / kind).read_bytes())
        (base / 'desktop').mkdir()
        if local:
            (folder / 'desktop').mkdir()
        if marker:
            (folder / 'Build.ps1').write_text('# inert', encoding='ascii')
        run(folder if local else base, expected, folder / 'Probe.exe')
    print('PASS source folder with/without Build.ps1, local desktop priority and portable root')
    print('OBSERVED changed Program.cs or changed nonempty bundle alone: no rebuild request')
    print('PASS pending marker selects check in source layout and returns 4 in two-line portable layout')
    print('PASS pending transaction makes preflight return 6 even without a rebuild request')
    (tmp/'Transaction.cs').write_text(transaction, encoding='utf-8')
    issue = False
    for profile in ('STANDALONE','INTEGRATED'):
        run(tmp, 0, csc, '/nologo', '/noconfig', '/codepage:65001', '/platform:x64',
            '/r:System.dll,System.Core.dll', '/define:'+profile, '/out:Transaction.exe', 'Transaction.cs')
        output = run(tmp, 0, tmp/'Transaction.exe').decode('ascii').splitlines()
        if not output or 'in-memory checks, failures=' not in output[-1]:
            raise ValueError('missing test result')
        for line in output:
            if line.startswith(('PASS ', 'OBSERVED ', 'ISSUE ')):
                print(line + (' '+profile if line==output[-1] else ''))
        issue |= any(line.startswith('ISSUE ') for line in output)
        if profile=='INTEGRATED' and report_integrity:
            for field in ('build-label','attach-label','overflow-layer','foreign-layer'):
                prefix='OBSERVED integrated '+field+' parsed='
                values=[s[len(prefix):] for s in output if s.startswith(prefix)]
                if values not in (['True'],['False']):
                    raise ValueError('missing report integrity observation')
                if values==['True']:
                    print('ISSUE integrated accepted inconsistent synthetic report',field)
                    issue=True
    return issue


def manifest(exe):
    # Static bytes only. Locate the one length-prefixed embedded ASCII release list.
    matches = list(re.finditer(rb'(?:[A-F0-9]{64}\r?\n){2}(?:[A-Za-z0-9_.]+\.cs\r?\n)*', exe))
    if len(matches) != 1:
        raise ValueError('release shape')
    m = matches[0]
    if int.from_bytes(exe[m.start()-4:m.start()], 'little') != len(m.group()):
        raise ValueError('release length')
    return m.group().decode('ascii').splitlines()


def receipt_status(data, installed):
    if data is None:
        return 'absent'
    if len(data) > 160:
        return 'oversized'
    try:
        decoded = data.decode('utf-8-sig')
    except UnicodeDecodeError:
        return 'malformed'
    if not re.fullmatch(r'[A-F0-9]{64}\n[A-F0-9]{64}', decoded):
        return 'malformed'
    return 'matched' if decoded == '\n'.join(installed) else 'stale'


def pair_origin(release, installed, receipt, source_tree):
    # Mirrors the hash/receipt gate ONLY, not VerifyBin's PE, SDK or runtime checks.
    if release[:2] == installed:
        return 'embedded'
    if len(release) > 2 and source_tree and receipt == 'matched':
        return 'local-receipt'
    return 'unrecognized'


def pair_tests():
    old, current = ['A'*64, 'B'*64], ['C'*64, 'D'*64]
    release = old + ['Program.cs']
    valid = '\n'.join(current).encode('ascii')
    cases = [
        (None, 'absent'), (valid, 'matched'), (b'\xef\xbb\xbf' + valid, 'matched'),
        (valid + b'\n', 'malformed'), (valid.replace(b'\n', b'\r\n'), 'malformed'),
        (valid.lower(), 'malformed'), (valid[:64], 'malformed'), (b'x'*161, 'oversized'),
        (b'\xff'*50, 'malformed'), (valid.replace(b'D', b'B'), 'stale'),
        (valid.replace(b'C', b'A'), 'stale')
    ]
    for data, expected in cases:
        actual = receipt_status(data, current)
        if (actual != expected or pair_origin(release, current, actual, True) !=
                ('local-receipt' if expected == 'matched' else 'unrecognized')):
            raise ValueError('receipt test')
    if (pair_origin(release, old, 'absent', True) != 'embedded'
            or pair_origin(release, old, 'stale', True) != 'embedded'
            or pair_origin(old, current, 'matched', True) != 'unrecognized'
            or pair_origin(release, current, 'matched', False) != 'unrecognized'):
        raise ValueError('pair origin test')
    print('PASS 15 synthetic receipt, pair and portable-policy cases')


def handshake(exe):
    old = b'TrayCreated' in exe
    new = all(t in exe for t in (b'ReadyLayer', b'Unfinished', b'RetryMarker', b'BeginRecord'))
    journal = all(t.encode('utf-16-le') in exe for t in ('upgrade.pending','upgrade.committed','upgrade.restored'))
    if old and not new and not journal and sha(exe) in OLD_ROOTS:
        return 'known-tray-only'
    if not old and new and journal:
        return 'recovery-markers'
    return 'unclassified'


def utf16(exe, *labels):
    return all(s.encode('utf-16-le') in exe for s in labels)


def orbit(exe):
    tags = [tag for tag in ('v2','v3') if utf16(exe,' ui=desktop-glass orbit='+tag)]
    return tags[0] if len(tags)==1 and utf16(exe,'actions-file sha256=') else 'unknown'


def compare_handshake(generation, required, emitted, will_update):
    if generation=='known-tray-only':
        return 'tray-only'
    if generation!='recovery-markers':
        return 'unclassified'
    if will_update:
        return 'awaiting-rebuild'
    if 'unknown' in (required, emitted):
        return 'unclassified'
    return 'orbit-match' if required==emitted else 'orbit-conflict'


def profile_tests():
    tags = [('actions-file sha256=', ' ui=desktop-glass orbit='+t) for t in ['v2','v3']]
    a,b = [' '.join(parts).encode('utf-16-le') for parts in tags]
    if [orbit(data) for data in [a,b,a+b,b'',b'v3']] != ['v2','v3','unknown','unknown','unknown']:
        raise ValueError('literal recognition')
    for gen,need,used,update,expected in (
        ('recovery-markers','v3','v2',False,'orbit-conflict'),
        ('recovery-markers','v2','v3',False,'orbit-conflict'),
        ('recovery-markers','v3','v3',False,'orbit-match'),
        ('recovery-markers','v3','v2',True,'awaiting-rebuild'),
        ('recovery-markers','v3','unknown',False,'unclassified'),
        ('known-tray-only','unknown','v3',True,'tray-only'),
        ('unclassified','v3','v3',False,'unclassified')
    ):
        if compare_handshake(gen,need,used,update)!=expected:
            raise ValueError('handshake test')
    print('PASS 12 orbit literal and pre/post-rebuild comparisons')


def inspect_entry(name, exe, release, installed, receipt, source_tree, emitted, will_update):
    generation = handshake(exe)
    profile = compare_handshake(generation,orbit(exe),emitted,will_update)
    origin = pair_origin(release, installed, receipt, source_tree)
    wrapped = (all(n in exe for n in (b'Amadeus.Entry', b'RunIntegrated'))
               and utf16(exe,'--verify-experience', '--local --desktop --verify --experience'))
    adapted = (all(n in exe for n in (b'MatchingPair',b'ExpectedBundle',b'LockBaked'))
               and utf16(exe,ORIGINAL,BAKED,'actor-baked.js'))
    print('OBSERVED',name,'integrationMarkers',wrapped,'listedSources',len(release)-2)
    print('OBSERVED',name,'embeddedHost',release[0],'embeddedActions',release[1])
    print('OBSERVED',name,'handshake',generation,'orbit',orbit(exe),'bakedPairGate',adapted,
          'verifyNative',utf16(exe,'--verify-native','--local --desktop --verify-native'),
          'pairOrigin',origin,'againstDisk',profile)
    if utf16(exe,'--verify-native') and (will_update or origin!='embedded'):
        print('OBSERVED',name,'installed-evidence gate unresolved: pending update or non-embedded pair')
    return profile,wrapped,origin


def candidate_check(root_release, staged_release, installed, receipt, source_tree):
    # Never turn an obsolete side candidate into a failure of the installed root.
    for name, rel in (('candidate','launcher-v1/Amadeus.exe'),
                      ('portable','launcher-v1/portable/Amadeus.exe')):
        try:
            exe = read(rel)
            release = manifest(exe)
            if (len(release)==2) != (name=='portable'):
                raise ValueError('candidate layout')
            extra = set(root_release[2:]) - set(release[2:])
            missing = set(release[2:]) - set(root_release[2:])
            print('OBSERVED',name,sha(exe),'sourceCount',len(release)-2,
                  'sameEmbeddedAsRoot',release[:2]==root_release[:2],
                  'pairAgainstProjectBin',pair_origin(release,installed,receipt,source_tree))
            if name=='candidate':
                print('OBSERVED candidate handshake',handshake(exe),'orbit',orbit(exe))
                if staged_release:
                    print('OBSERVED candidate sourceOrderMatchesStage',release[2:]==staged_release[2:],
                          'pairMatchesStage',release[:2]==staged_release[:2])
                print('OBSERVED extraInRoot',len(extra),'missingInRoot',len(missing),
                      'GlassArtInRootOnly','GlassArt.g.cs' in extra,
                      'ProductFilmInRootOnly','ProductFilm.cs' in extra)
        except (ValueError, OSError):
            print('UNVERIFIED',name,'separate artifact unavailable or changed')


def root_check():
    """Check disk identity without loading assemblies or touching live locks."""
    watched = ('Amadeus.exe', RECEIPT, PENDING, ORIGINAL_PATH, BAKED_PATH,
               'desktop/Program.cs', 'desktop/build.ps1') + COMPONENTS
    before = {k:stamp(k) for k in watched}
    root = read('Amadeus.exe')
    try:
        staged = read(ARTIFACT)
        staged_release = manifest(staged)
    except (ValueError, OSError):
        staged = staged_release = None
    binary = read(HOST)
    installed = [sha(binary), sha(read(ACTIONS))]
    info = before[RECEIPT]
    receipt = ('oversized' if info and info[-1] > 160 else
               receipt_status(read(RECEIPT,160) if info else None,installed))
    source_tree = all(before[k] for k in ('desktop/Program.cs','desktop/build.ps1'))
    pending = before[PENDING] is not None
    will_update = pending or any(not before[k] or before[k][-1]==0 for k in COMPONENTS)
    release = manifest(root)
    art = read(ORIGINAL_PATH)
    baked = read(BAKED_PATH) if before[BAKED_PATH] else None
    pair = (len(art)==14259913 and sha(art)==ORIGINAL and baked is not None
            and len(baked)==10504166 and sha(baked)==BAKED)
    if before != {k:stamp(k) for k in watched}:
        raise ValueError('installation changed during snapshot')
    if staged:
        print('OBSERVED root', sha(root), 'staged', sha(staged), 'byteEqual', root==staged)
    else:
        print('OBSERVED root', sha(root))
        print('UNVERIFIED staging output absent, changed or unrecognized')
    print('OBSERVED on-disk art matches reviewed pair',pair,'originalBytes',len(art),
          'bakedBytes',len(baked) if baked is not None else 'absent')
    print('OBSERVED installedHost', installed[0], 'installedActions',installed[1])
    print('OBSERVED disk host orbit',orbit(binary),'bakedPair',utf16(binary,ORIGINAL,BAKED,'actor-baked.js'),
          'expectedRebuild',will_update)
    args = installed,receipt,source_tree,orbit(binary),will_update
    profile,wrapped,origin = inspect_entry('root',root,release,*args)
    if staged and root!=staged:
        print('OBSERVED integration output differs from root; sourceOrderMatchesRoot',
              release[2:]==staged_release[2:])
        inspect_entry('staged',staged,staged_release,*args)
    print('OBSERVED root pairOrigin',origin,'receipt',receipt,'pending',pending,
          'matchesHistorical2213Host',installed[0]==OLD_HOST)
    if pending:
        print('OBSERVED pending marker requests a rebuild; disk identity is pre-launch evidence only')
    if origin == 'embedded' and receipt not in ('absent','matched'):
        print('OBSERVED conflicting receipt ignored by the embedded-pair branch')
    print('OBSERVED installed host UTF16 literals', {t:t.encode('utf-16-le') in binary for t in
                                         ('--desktop','monoMs=','heldMs=','readyMs=')})
    candidate_check(release,staged_release,installed,receipt,source_tree)
    print('UNVERIFIED running host, rebuild result, Explorer mount and first frame')
    if profile == 'tray-only':
        print('ISSUE root still uses historical tray-only handoff without the recovery journal')
    if profile == 'orbit-conflict':
        print('ISSUE root and installed host use different orbit report versions without a rebuild request')
    if profile == 'awaiting-rebuild':
        print('UNVERIFIED handshake after rebuild; repeat after normal upgrade')
    # The staging output can legitimately move ahead of the installed root.
    # It is never the production authority or a reason to hide a known issue.
    coherent = (wrapped and origin!='unrecognized'
                and 'Program.cs' in release and 'OrbitV2.g.cs' in release)
    return coherent and profile!='unclassified', profile in ('tray-only','orbit-conflict')


def main(static_only=False, strict=False, report_integrity=False):
    if HERE.resolve() != HERE or os.name != 'nt':
        return 2
    def code(path):
        return read('launcher-v1/' + path).decode('utf-8-sig').replace('\r\n', '\n')
    checks = code('src/Checks.cs')
    if sha(method(checks,'string VerifyBin(').encode()) != VERIFY:
        print('REVIEW VerifyBin logic changed, check receipt acceptance')
        return 2
    pair_tests()
    profile_tests()
    integrated, issue = root_check()
    if not static_only:
        launcher = code('src/Launcher.cs')
        src = reviewed_source(checks)
        transaction = transaction_source(code('src/Update.cs'), launcher)
        with tempfile.TemporaryDirectory(dir=HERE, prefix='fixture-') as temp:
            issue = probe(Path(temp), src, transaction, report_integrity) or issue
    if not integrated:
        print('REVIEW root version or disk pairing unresolved')
        return 2
    return int(strict and issue)


if __name__ == '__main__':
    try:
        if set(sys.argv[1:]) - {'--static','--strict','--report-integrity'}:
            sys.exit(2)
        extra='--report-integrity' in sys.argv
        if extra and '--static' in sys.argv:
            sys.exit(2)
        sys.exit(main(static_only='--static' in sys.argv, strict='--strict' in sys.argv,
                      report_integrity=extra))
    except (OSError, ValueError, subprocess.SubprocessError) as exc:
        print('REVIEW isolated launcher check', type(exc).__name__)
        sys.exit(2)
