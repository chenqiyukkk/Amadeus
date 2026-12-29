"""Static Amadeus source-distribution preflight. No execution, extraction or file writes.

python -I -S -B -X utf8 verify_release.py ABSOLUTE_ROOT --expect-version 20261228.1
The normal check reads just the index, the two initial sheets and the final sheet,
plus small static resources and binaries. --all-pages also streams every WebP.
--voices verifies just known project takes. No command reads .local user state.
"""
import argparse
import ast
import hashlib
import json
from pathlib import Path
import re
import stat
import struct
import sys

SDK = {
    'Microsoft.Web.WebView2.Core.dll': 'E6C517412C245C0F0D65FC494D4F7BF883EBA3CFD7023C3F66CC1FE774EC0A22',
    'Microsoft.Web.WebView2.WinForms.dll': '362EDE7ADC427FF631CD313418D6D331C01EB1F7874A5CA54911130739792145',
    'WebView2Loader.dll': '2F965E10AED3B356A408978A0E6D74EB86E3E722DD008FA9AD39F68884479E85',
}
PAIR = ('Amadeus.Desktop.exe', 'Amadeus.Actions.dll')
FALLBACK = {
    'avatar/kurisu2d/bundle.js': (15708644, '1BD8F55E3020054E3FF3BE82B81BFE1BC00E296E3096619CD788210D45150F40'),
    'desktop/actor-baked.js': (11982074, 'AE8AD25BF8CE1E24FF55D34FC1DA610AB7D05E4534030CF83BB837F0C75F0998'),
}
E = 'avatar/offline-stage/ensemble/'
VERSION = 'gsv-v5turbo-v1'


def check(condition, message):
    if not condition:
        raise ValueError(message)


def found(pattern, text):
    m = re.search(pattern, text, re.S)
    check(m, 'Missing source field ' + pattern)
    return m.group(1)


def digest(data):
    return hashlib.sha256(data).hexdigest().upper()


def filehash(path):
    h = hashlib.sha256()
    with path.open('rb') as f:
        for block in iter(lambda: f.read(256 * 1024), b''):
            h.update(block)
    return h.hexdigest().upper()


def check_local(path):
    st = path.lstat()
    check(not stat.S_ISLNK(st.st_mode) and not getattr(st, 'st_file_attributes', 0) & 0x400,
          'Launcher rejects redirected paths: ' + str(path))
    return st


class Folder:
    def __init__(self, root):
        self.root = Path(root)
        check(self.root.is_absolute() and '..' not in self.root.parts and not str(self.root).startswith(('\\\\', '//')),
              'Use an absolute local source-distribution path without "..".')
        self.checked = {self.root}
        for d in (*reversed(self.root.parents), self.root):
            check(stat.S_ISDIR(check_local(d).st_mode), 'Not a folder: ' + str(d))

    def path(self, name, *, directory=False, allow_missing=False):
        parts = name.replace('\\', '/').split('/')
        check(all(p and re.fullmatch(r'[A-Za-z0-9_.-]+', p) and p not in ('.', '..', '.local') for p in parts),
              'Unexpected component in project path')
        p = self.root
        for part in parts[:-1]:
            p /= part
            if p not in self.checked:
                check(stat.S_ISDIR(check_local(p).st_mode), 'Not a folder: ' + part)
                self.checked.add(p)
        p /= parts[-1]
        try:
            info = check_local(p)
        except FileNotFoundError:
            if allow_missing:
                return None
            raise
        check(stat.S_ISDIR(info.st_mode) if directory else stat.S_ISREG(info.st_mode) and info.st_size > 0,
              'Invalid resource: ' + name)
        return p

    def blob(self, name, max_bytes=8*1024*1024):
        p = self.path(name)
        check(p.stat().st_size <= max_bytes, 'Unusually large resource: ' + name)
        return p.read_bytes()

    def text(self, name):
        return self.blob(name).decode('utf-8-sig')


def release_sources(folder, expected):
    ver = found(r'\bRelease\s*=\s*"([0-9]{8}\.[0-9]+)"', folder.text('desktop/DesktopSettings.cs'))
    check(not expected or ver == expected, 'Unexpected source release: ' + ver)
    checks = folder.text('launcher-v1/src/Checks.cs')
    required = []
    for group in ['Resources', 'Service']:
        names = re.findall(r'@"([^"]+)"', found(group + r'\s*=\s*{(.*?)};', checks))
        check(len(names) >= 15, 'Missing release checklist: ' + group)
        required.extend(names)
    for name in required:
        folder.path(name)
    for name, (size, pin) in FALLBACK.items():
        p = folder.path(name)
        check(p.stat().st_size == size and filehash(p) == pin, 'Actor stamp mismatch: ' + name)
    names = sorted(p.name for p in folder.path('desktop', directory=True).glob('*.cs'))
    for must in ['Program.cs', 'OrbitV2.g.cs', 'GestureBook.Host.cs', 'AmbientPlayback.cs', 'FrameTransfer.cs',
                 'FrameVault.cs', 'EnsembleCatalog.cs', 'CompanionRoutine.cs', 'JapaneseSource.cs', 'ActorDropMenu.cs', 'ActorDropSelection.cs']:
        check(must in names, 'Missing desktop source ' + must)
    for name in names:
        folder.path('desktop/' + name)
    print(f'PASS release {ver}, {len(required)} launch resources, original and baked actor pins, {len(names)} desktop sources')
    return ver, names


def check_media(folder, full):
    cat = folder.text('desktop/EnsembleCatalog.cs')
    meta = json.loads(folder.text(E + 'manifest.json'))
    check(meta['version'] == 2 and meta['production'] is True and meta['actions'] == 49 and
          meta['costumes'] == ['classic', 'lab'], 'Unexpected actor production metadata')
    for field, key in [('Pages', 'pages'), ('PlayerSize', 'playerBytes'), ('ArchiveSize', 'archiveBytes')]:
        check(int(found(field + r'\s*=\s*([0-9]+)', cat)) == meta[key], 'Catalog size field: ' + field)
    for field, key in [('IndexHash', 'indexSHA256'), ('ScriptHash', 'playerSHA256')]:
        check(found(field + r'\s*=\s*"([0-9A-F]{64})"', cat) == meta[key], 'Catalog pin: ' + field)
    first = [int(x) for x in found(r'\bFirst\s*=\s*new int\[\]\s*{([^}]+)}', cat).split(',')]
    pages = meta['pages']
    large,small=meta['ppu'],meta['compact']
    check(large==1088 and small and small['ppu']==768 and meta['frames']==small['frames']==8540 and
          meta['clips']==138 and meta['counts']==dict(classic=4270,lab=4270),'Missing complete size variant')
    check(4 <= pages <= 100000 and len(first)==4 and first==meta['first'] and
          first[0]==0<first[1]<first[2]<first[3]<pages, 'Invalid costume first sheets')
    ids = json.loads(folder.text(E + 'actions.json'))
    order = [r['id'] for r in ids]
    expected = {'none': 0, **{r['id']: r['seconds'] for r in ids}}
    check(len(ids) == 49 and len(expected) == 50, 'Duplicate or missing action')
    player = folder.blob(E + 'player.js')
    check(len(player) == meta['playerBytes'] and digest(player) == meta['playerSHA256'], 'Player pin mismatch')
    for marker in (b'visibleAction', b'gestureCount', b'cancel-gesture', b'sheet-retry', b'sharedbufferreceived', b'/cells/'):
        check(marker in player, 'Missing player integration: ' + marker.decode())
    for source, payload in [('player.js', player), ('cues.js', folder.blob(E + 'cues.js'))]:
        m = re.search(rb'const durations=\{([^}]+)\};', payload)
        check(m, 'Missing durations in ' + source)
        durations = [x.split(':') for x in m[1].decode('ascii').split(',')]
        check(len(durations) == 50 and {k: float(v) for k, v in durations} == expected, 'Timing drift in ' + source)
    # Parse the pinned JS literal without executing code. A flat count of four
    # startup sheets alone would miss wrong costume offsets or mismatched tiers.
    check(player.count(b'const book=')==1,'Unexpected motion book count')
    book=json.loads(player.split(b'const book=',1)[1].split(b';\n',1)[0].decode('utf-8'))
    check(book['revision']==2 and len(book['sheets'])==pages and
          max(w*h for w,h in book['sheets'])==meta['maxPagePixels'],'Sheet table')
    groups=[(edition,coat) for edition in (book,book['compact']) for coat in meta['costumes']]
    last=first[1:]+[pages]
    for k,((edition,coat),a,b) in enumerate(zip(groups,first,last)):
        entries=edition['wardrobe'][coat]
        check(entries['idle']['frames'][0]['page']==a,'Wrong first sheet '+coat)
        check(edition['ppu']==[1088,1088,768,768][k] and len(entries)==69,'Wrong size or count')
        check(sum(len(q['frames']) for q in entries.values())==4270,'Total frame count drift')
        check({c['page'] for q in entries.values() for c in q['frames']}==set(range(a,b)),'Cross-wardrobe or missing page')
        check(set(order).issubset(entries),'Gallery and action names differ')
        for name,c in entries.items():
            t=book['wardrobe']['classic'][name]
            check((c['seconds'],c['fps'],c['steps'],len(c['frames']))==
                  (t['seconds'],t['fps'],t['steps'],len(t['frames'])),'Mismatched takes '+name)
            check(name not in expected or expected[name]==c['seconds'],'Action and animation clocks '+name)
    del book
    del player
    pack = folder.path(E + 'frames.pak')
    indexlen = 24 + 36 * pages
    total = pack.stat().st_size
    check(indexlen == meta['indexBytes'] and total == meta['archiveBytes'], 'Archive size mismatch')
    pick = set(range(pages)) if full else set(first + [pages - 1])
    with pack.open('rb') as f:
        header = f.read(indexlen)
        check(digest(header) == meta['indexSHA256'], 'Archive index pin mismatch')
        check(struct.unpack_from('<8sIIQ', header) == (b'AMD2WebP', 2, pages, total), 'Archive header mismatch')
        end = indexlen
        for i in range(pages):
            size, pin = struct.unpack_from('<I32s', header, 24 + 36 * i)
            check(12 <= size <= 16777216 and end + size <= total, f'Invalid sheet length at {i}')
            if i in pick:
                f.seek(end)
                head = f.read(12)
                check(struct.unpack('<4sI4s', head) == (b'RIFF', size - 8, b'WEBP'), f'Invalid WebP at {i}')
                h = hashlib.sha256(head)
                remaining = size - 12
                while remaining:
                    b = f.read(min(remaining, 256 * 1024))
                    check(b, f'Truncated sheet {i}')
                    h.update(b)
                    remaining -= len(b)
                check(h.digest() == pin, f'Sheet pin mismatch at {i}')
            end += size
        check(end == total, 'Unindexed archive bytes')
    print(f'PASS matching actor, {pages} sheet boundaries, {len(pick)} WebP hashes, {len(order)} cue timings')
    print('     player', meta['playerSHA256'], 'index', meta['indexSHA256'])
    posters = json.loads(folder.text(E + 'gestures.json'))
    cs = folder.text('desktop/GesturePosters.cs')
    keys = re.findall(r'"([a-z_]+)"', found(r'\bKeys\s*=\s*new string\[\]\s*{([^}]+)}', cs))
    check([r['id'] for r in posters['images']] == keys == order, 'Gesture book action order mismatch')
    for field, key in [('Width', 'w'), ('Height', 'h'), ('Columns', 'cols'), ('Rows', 'rows')]:
        check(int(found(field + r'\s*=\s*([0-9]+)', cs)) == posters[key], 'Poster layout mismatch: ' + field)
    check(posters['rows'] * posters['cols'] == len(order), 'Wrong number of poster cells')
    hashes = []
    check([x['wear'] for x in posters['targets']] == ['classic', 'lab'], 'Wrong poster costumes')
    for item in posters['targets']:
        wear = item['wear']
        path = folder.path(E + 'gestures-' + wear + '.png')
        pin = found(wear.title() + r'\s*=\s*"([0-9A-F]{64})"', cs)
        check(path.stat().st_size == item['bytes'] and filehash(path) == item['hash'] == pin, 'Poster pin: ' + wear)
        with path.open('rb') as f:
            head = f.read(24)
            check(head[:8] == b'\x89PNG\r\n\x1a\n' and struct.unpack('>II', head[16:]) ==
                  (posters['w'] * posters['cols'], posters['h'] * posters['rows']), 'Poster size: ' + wear)
        hashes.append(pin)
    print('PASS both native book poster hashes, action order and geometry')
    check(posters['rig']==meta['rig'] and posters['player']==meta['playerSHA256'], 'Wrong gallery edition')
    cells=posters['previews']
    check(len(cells)==2*len(order),'Incorrect preview count')
    motion=posters['motion']
    for field,key in [('TileW','tileW'),('TileH','tileH'),('Across','across'),('Bleed','gap')]:
        check(int(found(field+r'\s*=\s*([0-9]+)',cs))==motion[key], 'Moving thumbnail size '+field)
    for key,member in [('Starts','start'),('Counts','n'),('Covers','cover'),('Millis','ms')]:
        values=found(key+r'\s*=\s*new int\[\]\s*{([^}]+)}',cs)
        check(list(map(int,values.split(',')))==[c[member] for c in cells], 'C# gallery '+key)
    pins=re.findall(r'"([0-9A-F]{64})"',found(r'Hashes\s*=\s*new string\[\]\s*{([^}]+)}',cs))
    check(pins==[c['digest'] for c in cells],'Preview digest order')
    stream=folder.path(E+'gestures-motion.pak')
    check(stream.stat().st_size==int(found(r'MotionBytes\s*=\s*([0-9]+)',cs)),'Preview length')
    with stream.open('rb') as f:
        check(f.read(8)==b'AMDbooks','Preview header')
        for i,row in enumerate(cells):
            k=i%len(order)
            check(row['id']==order[k] and row['wear']==('lab' if i>=len(order) else 'classic'),'Wrong costume or action')
            check(row['ms']==round(ids[k]['seconds']*1000) and abs(row['n']-ids[k]['seconds']*15)<.6,'Incorrect thumbnail time')
            check(len(row['frames'])==row['n'] and row['frames'][row['cover']]==posters['images'][k]['frame'],'Wrong cover')
            check(f.tell()==row['start'] and 0<row['bytes']<5000000,'Gallery range')
            data=f.read(row['bytes']); cols=motion['across'];r=(row['n']+cols-1)//cols
            check(digest(data)==pins[i],'Gallery hash '+str(i))
            check(data[:8]==b'\x89PNG\r\n\x1a\n' and struct.unpack('>II',data[16:24])==(
                cols*(motion['tileW']+2*motion['gap']),r*(motion['tileH']+2*motion['gap'])),'Invalid preview PNG')
        check(f.read(1)==b'','Trailing thumbnail bytes')
    hashes.extend(pins)
    print('PASS',len(cells),'animated previews and',sum(row['n'] for row in cells),'thumbnail frames')
    return [meta['playerSHA256'], meta['indexSHA256']], hashes


def read_pe(blob, name, gui):
    check(blob[:2] == b'MZ', 'Invalid DOS header: ' + name)
    pe = struct.unpack_from('<I', blob, 60)[0]
    check(blob[pe:pe+6] == b'PE\0\0\x64\x86' and struct.unpack_from('<H', blob, pe+24)[0] == 0x20b,
          'Not an x64 PE32+ image: ' + name)
    if gui:
        check(struct.unpack_from('<H', blob, pe+24+68)[0] == 2 and b'level="asInvoker"' in blob,
              'Expected asInvoker GUI: ' + name)
    sections = struct.unpack_from('<H', blob, pe+6)[0]
    base = pe + 24 + struct.unpack_from('<H', blob, pe+20)[0]
    check(1 <= sections <= 96, 'Invalid section count')
    def offset(rva, size):
        for i in range(sections):
            begin, count, start = struct.unpack_from('<III', blob, base + 40*i + 12)
            if begin <= rva and rva + size <= begin + count:
                result = start + rva - begin
                check(result + size <= len(blob), 'Truncated CLR section')
                return result
        raise ValueError('CLR section missing in ' + name)
    cli = offset(*struct.unpack_from('<II', blob, pe + 24 + 112 + 14*8))
    size, major, minor, m, n, flags, entry, resources, length = struct.unpack_from('<IHHIIIIII', blob, cli)
    check(size >= 72 and flags & 1 and bool(entry) == gui, 'Unexpected CLR entry in ' + name)
    start = offset(m, n)
    md = blob[start:start+n]
    check(md.startswith(b'BSJB') and Path(name).stem.encode('ascii') + b'\0' in md, 'CLR metadata: ' + name)
    if not length:
        return md, b''
    start = offset(resources, length)
    return md, blob[start:start+length]


def binaries(folder, version, names, pins, posters):
    launcher = folder.blob('Amadeus.exe')
    host, actions = (folder.blob('desktop/bin/' + name) for name in PAIR)
    lm, resources = read_pe(launcher, 'Amadeus.exe', True)
    hm, _ = read_pe(host, PAIR[0], True)
    read_pe(actions, PAIR[1], False)
    pair = [digest(host), digest(actions)]
    check(folder.blob('desktop/bin/Amadeus.build', 160) == '\n'.join(pair).encode('ascii'), 'Amadeus.build mismatch')
    check(b'Release.txt\0' in lm, 'No launcher Release.txt resource')
    size = struct.unpack_from('<I', resources)[0]
    check(130 < size <= len(resources)-4 and size <= 65536, 'Invalid Release.txt extent')
    release = resources[4:4+size].decode('ascii').splitlines()
    check(release[:2] == pair, 'Launcher pins differ from installed host/actions binary pair')
    check(sorted(release[2:]) == names, 'Launcher source allowlist differs from desktop/*.cs')
    shared = [' ui=companion', 'motion-v2.txt', 'player.js', '--verify-native'] + pins + [p[1] for p in FALLBACK.values()]
    for tag, metadata, extra in (
        ('launcher', lm, ['desktop\\actor-baked.js', '--local --desktop']),
        ('host', hm, ['构建 ' + version, 'sheet-retry', 'cancel-gesture', 'voice-v1.txt', 'voice-options-v1.txt',
                      'ja-JP', 'zh-CN', 'silent', VERSION] + posters),
    ):
        for value in shared + extra:
            check(value.encode('utf-16le') in metadata, tag + ' missing current marker: ' + value)
        check(' ui=desktop-glass orbit='.encode('utf-16le') not in metadata, tag + ' has old handshake')
    for key in ('Integrated', 'RunIntegrated', 'LockBaked', 'LockEnsemble', 'FrameVault', 'EnsembleCatalog'):
        check(key.encode('ascii') in lm, 'Launcher contract missing ' + key)
    for key in ('FrameVault', 'SheetRequest', 'PostSharedBufferToScript', 'ActorDropMenu', 'GestureBook',
                'CompanionCuePlaying', 'RestoreVoiceChoice', 'CancelRoutine', 'PlayCompanionCue', 'SelectVoice'):
        check(key.encode('ascii') in hm, 'Desktop contract missing ' + key)
    print('PASS x64 managed images, GUI manifests, embedded binary pair, source names, release and actor pins')
    print('     launcher', digest(launcher))
    print('     desktop ', pair[0])
    print('     actions ', pair[1])
    for name, pin in SDK.items():
        check(filehash(folder.path('desktop/bin/' + name)) == pin and pin.encode('utf-16le') in lm,
              'Wrong WebView2 component: ' + name)
    allowed = set(SDK) | set(PAIR) | {'Amadeus.build', 'WebView2-LICENSE.txt', 'WebView2-NOTICE.txt'}
    extras = []
    for path in folder.path('desktop/bin', directory=True).iterdir():
        if path.name not in allowed:
            extras.append(path.name)
        else:
            folder.path('desktop/bin/' + path.name)
    check(not extras, 'Launcher rejects extra desktop/bin entries: ' + ', '.join(sorted(extras)))
    cache = folder.path('desktop/.cache', directory=True, allow_missing=True)
    if cache is not None:
        check(folder.path('desktop/.cache/native-rebuild', allow_missing=True) is None,
              'Pending launcher rebuild flag present')
    print('PASS launcher bin allowlist, SDK pins, no pending cold rebuild')


def voices(folder):
    # Read literal, project-defined take ids only. Never enumerate runtime cache directories.
    fixed = ast.parse(folder.text('conversation/fixed_lines.py'))
    lines = {}
    for entry in fixed.body:
        if not isinstance(entry, ast.Assign) or not isinstance(entry.value, ast.Dict):
            continue
        if not any(isinstance(t, ast.Name) and t.id in ('PHRASES', 'OFFLINE_PHRASES') for t in entry.targets):
            continue
        for k, v in zip(entry.value.keys, entry.value.values):
            check(isinstance(v, ast.Call) and isinstance(v.func, ast.Name) and v.func.id == 'Phrase', 'Bad phrase')
            lines[ast.literal_eval(k)] = tuple(ast.literal_eval(arg) for arg in v.args[:2])
    check(len(lines) == 32, 'Incomplete base speech library')
    for row in folder.text('conversation/companion_lines.tsv').splitlines():
        group, key, zh, ja = row.split('\t')
        check(group in ('Drop', 'Aside', 'Gesture') and lines.setdefault(key, (zh, ja)) == (zh, ja), 'Ambiguous role take')
    check(len(lines) == 237, 'Incomplete role speech library')
    for key, values in lines.items():
        check(re.fullmatch(r'[a-zA-Z0-9_][a-zA-Z0-9_.-]*', key), 'Unexpected take ID')
        for locale, text in zip(('zh-CN', 'ja-JP'), values):
            name = f'conversation/.voice_cache/{VERSION}/{key}.{locale}.wav'
            raw = folder.blob(name, 44 + 96000 * 15 + 4096)
            riff, total, wav, fmt, fs, kind, ch, rate, byte_rate, align, bits, data, pcm = struct.unpack_from('<4sI4s4sIHHIIHH4sI', raw)
            check((riff, total, wav, fmt, fs, kind, ch, rate, byte_rate, align, bits, data) ==
                  (b'RIFF', len(raw)-8, b'WAVE', b'fmt ', 16, 1, 1, 48000, 96000, 2, 16, b'data') and
                  38400 <= pcm <= 1440000 and not pcm % 2, 'Invalid fixed WAV: ' + name)
            tag, size = struct.unpack_from('<4sI', raw, 44 + pcm)
            check(tag == b'amds' and 0 < size <= 4096 and len(raw) == 52 + pcm + size + size % 2,
                  'Invalid WAV footer: ' + name)
            meta = json.loads(raw[52+pcm:52+pcm+size].decode('utf-8'))
            check(meta == dict(model=VERSION, locale=locale, id=key, text=text, sha256=digest(memoryview(raw)[44:44+pcm]).lower()),
                  'Mismatched fixed speech metadata: ' + name)
    print(f'PASS {len(lines)} static phrases, {len(lines)*2} matching bilingual PCM hashes, locale and text')


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('root', type=Path, help='Absolute local Amadeus source-distribution root')
    p.add_argument('--expect-version', help='Required release in source and compiled settings')
    p.add_argument('--source-only', action='store_true', help='Before building only. Skip all binary checks')
    p.add_argument('--all-pages', action='store_true', help='Hash every archive page, about 1.6 GB')
    p.add_argument('--voices', action='store_true', help='Hash the complete set of known fixed voice takes')
    args = p.parse_args()
    folder = Folder(args.root)
    version, names = release_sources(folder, args.expect_version)
    pins, posters = check_media(folder, args.all_pages)
    if args.voices:
        voices(folder)
    if not args.source_only:
        binaries(folder, version, names, pins, posters)
    print('PASS static preflight (no execution); ' + ('source only, binaries NOT checked' if args.source_only else 'source + release binaries'))


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError, KeyError, TypeError, IndexError, SyntaxError, struct.error) as exc:
        sys.stdout.flush()
        print('FAIL', exc, file=sys.stderr)
        sys.exit(1)
