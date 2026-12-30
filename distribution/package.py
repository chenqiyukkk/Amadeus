"""Build a fresh, pinned Windows x64 distribution. Never traverse a user's app tree."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import stat
import zipfile

import compact
from compact import ENSEMBLE, require, sha
import compile as host
import content
from content import ASSETS, Folder, QA, ROOT
import recognition
import runtime

RELEASE = '20261230.1'
FILENAME = f'Amadeus-{RELEASE}-Windows-x64.zip'
DOCS = {'README.txt': 'Quickstart.md', 'THIRD-PARTY.txt': 'ThirdParty.md'}
# Derived from the SHA-256 pinned .12 distribution. The Python digest binds
# the complete, sorted set of 233 relative paths and their individual hashes.
PYTHON_12 = '0d01fb907346d7ac426f6de8bf02bededb82c1d52e918a38578db15318ca649a'
ASR_12 = {
    'Recognize.exe': '61908799674B5D2603F974D6B56D6FD0F3ACC07AB3954761825E54E8954A4A96',
    'whisper.cpp-MIT.txt': '94F29BBED6A22C35B992C5C6EBF0E7C92F13B836B90F36F461C9CF2F0F1D010D',
}


def check_reused_runtime(names, read):
    embedded = sorted(n for n in names if n.startswith('.venv/'))
    require(len(embedded)==233, 'Incomplete .12 embedded Python inventory')
    hashes = ''.join(f'{hashlib.sha256(read(n)).hexdigest()}  {n}\n' for n in embedded)
    require(hashlib.sha256(hashes.encode('ascii')).hexdigest()==PYTHON_12, 'Embedded Python drift')
    for name, digest in ASR_12.items():
        require(sha(read(recognition.LIBRARY+'/'+name))==digest, 'Pinned ASR drift '+name)
    return set(embedded)


def own_text(name):
    doc = (ROOT/'distribution'/DOCS[name]).read_text('utf-8-sig')
    return doc.replace('\n','\r\n').encode('utf-8-sig')


def docs(out):
    for name in DOCS:
        content.save(out,name,own_text(name))


def build(cache, work, installed):
    media = Folder(installed)
    work.mkdir(parents=True,exist_ok=False)
    out = work/'Amadeus'
    stage = work/'host'
    (stage/'desktop').mkdir(parents=True)
    compact.compact(ROOT, media, stage, out)
    host.build(ROOT, stage, out)
    runtime.install(cache,out)
    recognition.build(cache, work/'cpu',out)
    content.stage(media,out)
    docs(out)
    return out


def files(out):
    inventory = {}
    for path in out.rglob('*'):
        st = path.lstat()
        require(not getattr(st,'st_file_attributes',0) & stat.FILE_ATTRIBUTE_REPARSE_POINT,
                'Redirected file in release')
        if stat.S_ISDIR(st.st_mode):
            continue
        key = path.relative_to(out).as_posix()
        require(stat.S_ISREG(st.st_mode) and key.lower() not in inventory, 'Bad or duplicate file')
        inventory[key.lower()] = key
    return set(inventory.values())


def check_runtime(out, cache):
    observed = set()
    for name, digest in runtime.PINS.items():
        wheel = name.endswith('.whl')
        target = Path('.venv/Lib/site-packages' if wheel else '.venv/Scripts')
        path = (cache/'wheels' if wheel else cache)/name
        require(sha(path.read_bytes())==digest.upper(), 'Untrusted build input '+name)
        with zipfile.ZipFile(path) as z:
            for entry in z.infolist():
                if entry.is_dir():
                    continue
                key = (target/entry.filename).as_posix()
                expected = z.read(entry)
                if key=='.venv/Scripts/python314._pth':
                    expected=b'python314.zip\r\n.\r\n..\\Lib\\site-packages\r\n..\\..\r\n'
                require(key not in observed and (out/key).read_bytes()==expected, 'Runtime drift '+key)
                observed.add(key)
    return observed


def check(out, cache):
    actual = files(out)
    python_files = (check_runtime(out,cache) if cache is not None else
                    check_reused_runtime(actual, lambda name: (out/name).read_bytes()))
    expected = (content.sources() | set(ASSETS) | set(DOCS) | {'Amadeus.exe'} |
                {ENSEMBLE+'/'+f for f in ('player.js','manifest.json','frames.pak')} |
                {'desktop/bin/'+f for f in host.BIN} |
                {recognition.LIBRARY+'/'+f for f in recognition.FILES} | python_files)
    require(expected==actual, f'Unexpected or missing release paths: {sorted(expected ^ actual)[:4]}')
    for name in content.sources():
        require((out/name).read_bytes()==content.source_bytes(name,out), 'Program drift '+name)
    for name in DOCS:
        require((out/name).read_bytes()==own_text(name), 'Documentation drift')
    for name, digest in ASSETS.items():
        require(sha((out/name).read_bytes())==digest, 'Media drift '+name)
    QA['voices'](Folder(out))
    gallery=(out/'integration/voice-acceptance/listen.html').read_text('utf-8-sig')
    catalog=json.loads(gallery.split('<script id="catalog" type="application/json">')[1].split('</script>')[0])
    require(catalog['version']=='gsv-v5turbo-v1' and len(catalog['records'])==237 and
            {f"conversation/.voice_cache/{catalog['version']}/{r['id']}.{loc}.wav"
             for loc in ('zh-CN','ja-JP') for r in catalog['records']}==
            {key for key in ASSETS if key.endswith('.wav')},'Listen page and clips differ')
    asr=out/recognition.LIBRARY
    require(sha((asr/'whisper.bin').read_bytes())==recognition.PINS[recognition.MODEL][1], 'ASR model')
    require(sha((asr/'Whisper-MIT.txt').read_bytes())==recognition.PINS['Whisper-MIT.txt'][1], 'Whisper notice')
    if cache is not None:
        with zipfile.ZipFile(cache/'whisper.cpp.zip') as z:
            require((asr/'whisper.cpp-MIT.txt').read_bytes()==z.read('whisper.cpp-'+recognition.REV+'/LICENSE'),
                    'whisper.cpp notice')
    sub=out/ENSEMBLE
    meta=json.loads((sub/'manifest.json').read_bytes())
    player=(sub/'player.js').read_bytes()
    require(sha(player)==meta['playerSHA256']=='46BBE7848108B349BDA85F468EE5F821365DF63D640D747C545BF69DCC5160D9'
            and meta['indexSHA256']=='14468D5AA27E55F355BB6F656ACEC9E4FA84B55F0DC38A357387EF76DA1866E2'
            and meta['playerBytes']==len(player) and meta['frames']==8540, 'Unexpected portable actor pins')
    _, book, _=compact.unpack_book(player)
    compact.inspect_book(book,json.loads((sub/'actions.json').read_bytes()),meta['first'])
    facts=compact.verify_pack(sub/'frames.pak',meta,book['sheets'])
    require(all(meta[k]==v for k,v in facts.items()),'Motion manifest does not describe the archive')
    launcher=(out/'Amadeus.exe').read_bytes()
    desktop=out/'desktop/bin'
    application=(desktop/'Amadeus.Desktop.exe').read_bytes()
    require(RELEASE.encode('utf-16le') in application, 'Desktop release does not match '+RELEASE)
    pair=(sha(application)+'\n'+sha((desktop/'Amadeus.Actions.dll').read_bytes()))
    require((desktop/'Amadeus.build').read_bytes()==pair.encode() and
            (pair.replace('\n','\r\n')+'\r\n').encode() in launcher,'Launcher / host hashes')
    QA['read_pe']((desktop/'Amadeus.Actions.dll').read_bytes(),'Amadeus.Actions.dll',False)
    for name, blob in [('Amadeus.exe',launcher),('Amadeus.Desktop.exe',application)]:
        QA['read_pe'](blob,name,True)
        for key in ('indexSHA256','playerSHA256'):
            require(meta[key].encode('utf-16le') in blob, name+' missing '+key)
    for name, digest in QA['SDK'].items():
        require(sha((desktop/name).read_bytes())==digest, name)
    for name in sorted(actual):
        if name.startswith('.venv/') or Path(name).suffix in ('.wav','.pak','.png'):
            continue
        data=(out/name).read_bytes()
        if name=='desktop/bin/Amadeus.Desktop.exe':
            # Literal synthetic protected folder in OrganizationChecks.cs.
            data=data.replace(r'D:\Users\test'.encode('utf-16le'),b'')
        for pattern in (rb'(?i)[a-z]:[\\/]+users[\\/]+',rb'-----BEGIN [A-Z ]*PRIVATE KEY-----',
                        rb'\b(?:gh[pousr]_|github_pat_|sk-proj-)[a-zA-Z0-9_-]{24,}'):
            require(not re.search(pattern, data) and not re.search(pattern, data.replace(b'\0', b'')),
                    'Private data review required: '+name)
    print('PASS exact release inventory',len(actual),'files, embedded binary hashes and all 2666 sheets')
    return sorted(actual)


def pack(out, cache):
    names=check(out,cache)
    archive=out.parent/FILENAME
    with zipfile.ZipFile(archive,'x',compression=zipfile.ZIP_DEFLATED,compresslevel=6) as z:
        for name in names:
            method=zipfile.ZIP_STORED if name.endswith(('.pak','.png','.zip')) else zipfile.ZIP_DEFLATED
            z.write(out/name,'Amadeus/'+name,compress_type=method)
    with archive.open('rb') as f:
        digest=hashlib.file_digest(f,'sha256').hexdigest()
    (out.parent/'SHA256SUMS.txt').write_bytes((digest+'  '+archive.name+'\n').encode('ascii'))
    print('ZIP', archive.name, archive.stat().st_size, digest)
    return archive


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--cache',type=Path,required=True,help='Pinned dependencies, outside source and release')
    parser.add_argument('--fetch',action='store_true',help='Allow downloading missing pinned dependencies')
    parser.add_argument('--work',type=Path,required=True,help='New local output directory')
    parser.add_argument('--assets',type=Path,required=True,help='Authorized, matching full .12 application directory')
    args=parser.parse_args()
    cache, work, installed=(p.absolute() for p in (args.cache,args.work,args.assets))
    if args.fetch:
        runtime.fetch(cache)
        recognition.prepare(cache,download=True)
    out=build(cache,work,installed)
    pack(out,cache)


if __name__=='__main__':
    main()
