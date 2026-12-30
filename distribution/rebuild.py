"""Offline rebuild from the exact .12 portable ZIP and a local WebView2 SDK.

Use --prepare to compile before the installer and documentation are ready.
Use --repack PATH only with your own trusted prior --work directory. Its
receipt detects stale inputs and changed binaries, not untrusted publishers.
Every invocation uses the current checkout for scripts and documentation.
"""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import zipfile

import compact
from compact import ENSEMBLE, require, sha
import compile as host
import content
from content import ASSETS, Folder, QA, ROOT
import package
import recognition

BASE_SHA = '4399cf1adc47eb30b1d4e4172b53bad0252c1fbf3f3c45d6b764641b7e54a51e'
ACTOR = {ENSEMBLE+'/'+name for name in ('player.js', 'manifest.json', 'frames.pak')}
ASR = {recognition.LIBRARY+'/'+name for name in recognition.FILES}
BINARIES = {'Amadeus.exe'} | {'desktop/bin/'+name for name in host.BIN}
RECEIPT = 'portable-build.json'


class ApprovedMedia:
    def __init__(self, archive):
        self.archive = archive

    def blob(self, name, limit):
        require(name in ASSETS, 'Unexpected licensed asset '+name)
        info = self.archive.getinfo('Amadeus/'+name)
        require(0 < info.file_size <= limit, 'Unexpected media length '+name)
        return self.archive.read(info)

    def text(self, name):
        return (ROOT/name).read_text('utf-8-sig')


def inspect(archive):
    names = set()
    for item in archive.infolist():
        parts = item.filename.split('/')
        require(parts[0]=='Amadeus' and len(parts)>1 and
                all(re.fullmatch(r'[a-zA-Z0-9_.+-]+', p) and p not in ('.','..') for p in parts),
                'Invalid .12 archive path')
        names.add('/'.join(parts[1:]))
    require(len(archive.infolist())==len({n.lower() for n in names})==777, 'Unexpected .12 inventory')
    require((set(ASSETS) | ASR | ACTOR) <= names, 'Incomplete .12 media')
    def read(name):
        return archive.read('Amadeus/'+name)
    python = package.check_reused_runtime(names, read)
    manifest = read(ENSEMBLE+'/manifest.json')
    require(sha(manifest)=='0EB7BDECE8DF7A070B4A622B09121215A1E502B809A3CB451ADBD494DD9CFDE5',
            'Unrecognized .12 compact actor')
    meta = json.loads(manifest)
    player = read(ENSEMBLE+'/player.js')
    require(sha(player)==meta['playerSHA256'], 'Portable player drift')
    _, book, _ = compact.unpack_book(player)
    compact.inspect_book(book, json.loads((ROOT/ENSEMBLE/'actions.json').read_bytes()), meta['first'])
    template = (ROOT/'desktop/EnsembleCatalog.cs').read_text('utf-8')
    return compact.bind(template, meta).encode(), python | ASR | ACTOR


def source_id(catalog):
    names = set(host.inputs(ROOT))
    require({'desktop/EnsembleCatalog.cs', 'distribution/PortableSpeech.cs'} <= names,
            'Missing tracked portable source')
    require(not any(p.relative_to(ROOT).as_posix() not in names for p in (ROOT/'desktop').glob('*.cs')),
            'Untracked desktop source would not enter the portable build')
    names.update(('distribution/compile.py', 'distribution/compact.py', 'distribution/rebuild.py'))
    digests = {n: sha((ROOT/n).read_bytes()) for n in names}
    digests['generated-catalog'] = sha(catalog)
    digests['sdk'] = host.SDK_SHA
    digests['base'] = BASE_SHA
    digests['release'] = package.RELEASE
    return sha(json.dumps(digests, sort_keys=True).encode())


def binaries(work, sdk, catalog, previous):
    out = work/'Amadeus'
    before = source_id(catalog)
    if previous:
        folder = Folder(previous)
        receipt = json.loads(folder.blob(RECEIPT))
        require(receipt['source']==before, 'Host build inputs changed. Compile again without --repack.')
        for name in sorted(BINARIES):
            data = folder.blob('Amadeus/'+name, 32*1024*1024)
            require(sha(data)==receipt['binaries'][name], 'Prepared binary changed '+name)
            content.save(out, name, data)
    else:
        stage = work/'host'
        content.save(stage, 'desktop/EnsembleCatalog.cs', catalog)
        host.build(ROOT, stage, out, sdk=sdk)
    require(source_id(catalog)==before, 'Host inputs changed while building')
    require(package.RELEASE.encode('utf-16le') in (out/'desktop/bin/Amadeus.Desktop.exe').read_bytes(),
            'Desktop release does not match '+package.RELEASE)
    hashes = {n: sha((out/n).read_bytes()) for n in sorted(BINARIES)}
    content.save(work, RECEIPT, json.dumps(dict(source=before, binaries=hashes), indent=2).encode())
    print('PASS verified host build receipt', before)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--base', required=True, type=Path, help='Unchanged 20261229.12 Windows x64 ZIP')
    parser.add_argument('--sdk', type=Path, default=ROOT/host.SDK, help='Local WebView2 1.0.3537.50 nupkg')
    parser.add_argument('--work', type=Path, help='New, empty output path, outside the checkout')
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--preflight', action='store_true', help='Verify build inputs without compiling or writing')
    mode.add_argument('--prepare', action='store_true', help='Compile and record host and launcher hashes only')
    mode.add_argument('--repack', type=Path, help='Reuse verified binaries from a trusted earlier work directory')
    args = parser.parse_args()
    if not args.preflight and not args.work:
        parser.error('--work is required for a build')
    require(sha(args.sdk.read_bytes())==host.SDK_SHA, 'Provide the pinned local WebView2 SDK')
    with args.base.open('rb') as stream:
        require(hashlib.file_digest(stream,'sha256').hexdigest()==BASE_SHA, 'Expected original .12 ZIP')
        stream.seek(0)
        with zipfile.ZipFile(stream) as archive:
            catalog, reusable = inspect(archive)
            media = ApprovedMedia(archive)
            if args.preflight:
                for name, digest in ASSETS.items():
                    require(sha(media.blob(name,32*1024*1024))==digest, 'Wrong asset '+name)
                QA['voices'](media)
                print('PASS .12 ZIP, SDK, compact actor, Python, ASR, media and build inputs', source_id(catalog))
                return
            work = args.work.absolute()
            work.mkdir(parents=True, exist_ok=False)
            Folder(work)
            binaries(work, args.sdk, catalog, args.repack.absolute() if args.repack else None)
            if args.prepare:
                return
            out = work/'Amadeus'
            # No executable from the old desktop, user data or unlisted files.
            for name in sorted(reusable):
                target = out/name
                target.parent.mkdir(parents=True, exist_ok=True)
                with archive.open('Amadeus/'+name) as src, target.open('xb') as dst:
                    shutil.copyfileobj(src, dst, 1024*1024)
            content.stage(media, out)
    package.docs(out)
    package.pack(out, cache=None)


if __name__=='__main__':
    main()
