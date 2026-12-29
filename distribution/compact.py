"""Losslessly select the complete 768-ppu wardrobe, pin the new index in BOTH binaries."""
import hashlib
import json
import re
import struct
from pathlib import Path

ENSEMBLE = 'avatar/offline-stage/ensemble'
HEADER = struct.Struct('<8sIIQ')
ROW = struct.Struct('<I32s')
INDEX = 'E7BDB04C6291D412DE8DAF9A416A7D8875DA5CD58D0E3B18648D1C296176430E'
PLAYER = '4C0EA5D7480688FB963492158E380176230C9BE4D6D05210192BBA5704D366BF'


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def sha(raw):
    return hashlib.sha256(raw).hexdigest().upper()


def unpack_book(script):
    source = script.decode('utf-8')
    marker = 'const book='
    require(source.count(marker) == 1, 'Motion book marker')
    pos = source.index(marker) + len(marker)
    book, end = json.JSONDecoder().raw_decode(source, pos)
    return source[:pos], book, source[end:]


def inspect_book(book, actions, first):
    require(book['ppu'] == 768 and not book.get('compact'), 'One complete 768 tier required')
    require(len(actions) == 49 and len(set(row['id'] for row in actions)) == 49, 'Action count')
    require(first == [0, 1336] and len(book['sheets']) == 2666, 'One sheet range per costume')
    for coat, low, high in zip(('classic', 'lab'), first, first[1:] + [len(book['sheets'])]):
        takes = book['wardrobe'][coat]
        require(len(takes) == 69 and takes['idle']['frames'][0]['page'] == low, coat)
        require(all(takes[a['id']]['seconds'] == a['seconds'] for a in actions), 'Action clocks')
        used, count = set(), 0
        for name, take in takes.items():
            require(len(take['frames']) > 0 and take['seconds'] > 0, name)
            for frame in take['frames']:
                page = frame['page']
                require(low <= page < high, 'Costume boundary')
                used.add(page)
                count += 1
                width, height = book['sheets'][page]
                for box in [frame['rect']] + [patch[1:] for patch in frame.get('patches', [])]:
                    x, y, w, h = box[:4]
                    require(0 <= x < x+w <= width and 0 <= y < y+h <= height, 'Bad crop ' + name)
        require(used == set(range(low, high)) and count == 4270, 'Frame or sheet gap')


def verify_pack(src, meta, sheets, output=None, skip=0):
    with src.open('rb') as stream:
        head = stream.read(HEADER.size + ROW.size * meta['pages'])
        require(sha(head) == meta['indexSHA256'], 'Index hash')
        require(HEADER.unpack_from(head) == (b'AMD2WebP', 2, meta['pages'], src.stat().st_size), 'Header')
        rows = list(ROW.iter_unpack(head[HEADER.size:]))
        require(len(rows) - skip == len(sheets), 'Sheet count')
        offset = len(head) + sum(n for n, _ in rows[:skip])
        stream.seek(offset)
        index_len = HEADER.size + ROW.size * len(sheets)
        total = index_len + sum(n for n, _ in rows[skip:])
        require(total == index_len + src.stat().st_size - offset, 'Archive extent')
        index = HEADER.pack(b'AMD2WebP', 2, len(sheets), total) + head[HEADER.size + ROW.size*skip:]
        if output:
            output.write(index)
        for i, (size, digest) in enumerate(rows[skip:]):
            require(25 <= size <= 16777216, 'Sheet size')
            raw = stream.read(size)
            require(hashlib.sha256(raw).digest() == digest, f'Bad sheet {i}')
            require(struct.unpack_from('<4sI4s4s', raw) == (b'RIFF', size-8, b'WEBP', b'VP8L')
                    and raw[20] == 47, 'Lossless WebP')
            bits, = struct.unpack_from('<I', raw, 21)
            require([1+(bits & 16383), 1+((bits >> 14) & 16383)] == sheets[i], 'Sheet geometry')
            if output:
                output.write(raw)
        require(not stream.read(1), 'Trailing archive data')
        return dict(pages=len(sheets), archiveBytes=total, indexBytes=index_len, indexSHA256=sha(index))


def bind(template, meta):
    pins = {'Pages': str(meta['pages']), 'PlayerSize': str(meta['playerBytes']),
            'ArchiveSize': str(meta['archiveBytes'])+'L', 'IndexHash': '"'+meta['indexSHA256']+'"',
            'ScriptHash': '"'+meta['playerSHA256']+'"', 'First': 'new int[] { '+', '.join(map(str, meta['first']))+' }'}
    for name, value in pins.items():
        template, count = re.subn(r'\b'+name+r' = [^,;]+(?=, PlayerSize|;)' if name != 'First'
                                  else r'First = new int\[\] \{[^}]+\}', name+' = '+value, template)
        require(count == 1, 'Missing build pin ' + name)
    return template


def compact(project, media, work, out):
    src = project / ENSEMBLE
    target = out / ENSEMBLE
    target.mkdir(parents=True, exist_ok=True)
    script = (src/'player.js').read_bytes()
    meta = json.loads((src/'manifest.json').read_bytes())
    require(sha(script) == meta['playerSHA256'] == PLAYER and meta['indexSHA256'] == INDEX,
            'Use the reviewed 20261229.12 source and motion archive together')
    prefix, book, suffix = unpack_book(script)
    skip = meta['first'][2]
    small = book.pop('compact')
    for wear, takes in small['wardrobe'].items():
        full = book['wardrobe'][wear]
        require(set(full) == set(takes), 'Missing take')
        for name, take in takes.items():
            require(all(full[name][key] == take[key] for key in ('seconds', 'fps', 'steps')) and
                    len(full[name]['frames']) == len(take['frames']), 'Clock mismatch')
            for fr in take['frames']:
                fr['page'] -= skip
    book.update(small)
    book['sheets'] = book['sheets'][skip:]
    first = [x-skip for x in meta['first'][2:]]
    inspect_book(book, json.loads((src/'actions.json').read_bytes()), first)
    player = (prefix + json.dumps(book, ensure_ascii=False, separators=(',', ':')) + suffix).encode()
    with (target/'frames.pak').open('xb') as f:
        new = verify_pack(media.path(ENSEMBLE+'/frames.pak'), meta, book['sheets'], f, skip)
    meta.update(new, first=first, playerBytes=len(player), playerSHA256=sha(player),
                maxPagePixels=max(w*h for w, h in book['sheets']))
    meta.update(meta.pop('compact'))
    meta['compact'] = None
    (target/'player.js').write_bytes(player)
    (target/'manifest.json').write_bytes((json.dumps(meta, indent=2)+'\n').encode())
    source = project/'desktop/EnsembleCatalog.cs'
    (work/'desktop/EnsembleCatalog.cs').write_bytes(bind(source.read_text('utf-8'), meta).encode())
    print(f"PASS {meta['pages']} original lossless sheets, {meta['frames']} frames, {meta['clips']} clips, "
          f"{meta['archiveBytes']} bytes, index {meta['indexSHA256']}")
