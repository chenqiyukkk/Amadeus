"""Pinned x64 runtime. No user-site packages, pip or registry lookup at run time."""
import hashlib
import json
from pathlib import Path, PurePosixPath
import urllib.request
import zipfile

from compact import require

PINS = {
    "python-3.14.11-embed-amd64.zip": "52b9775fe08eb7344068fb2ea161482cd78fdccbbe921603271cd60aaaec5964",
    "aiohappyeyeballs-2.7.1-py3-none-any.whl": "9243213661e29250eb41368e5daa826fc017156c3b8a11440826b2e3ed376472",
    "aiohttp-3.14.5-cp314-cp314-win_amd64.whl": "6f967dde489ca6a8c02d093ab245d2cbf50ccb5c36adf0188b17b0ca39d24b67",
    "aiosignal-1.4.0-py3-none-any.whl": "053243f8b92b990551949e63930a839ff0cf0b0ebbe0597b0f3fb19e1a0fe82e",
    "attrs-26.1.0-py3-none-any.whl": "c647aa4a12dfbad9333ca4e71fe62ddc36f4e63b2d260a37a8b83d2f043ac309",
    "frozenlist-1.8.0-cp314-cp314-win_amd64.whl": "3e0761f4d1a44f1d1a47996511752cf3dcec5bbdd9cc2b4fe595caf97754b7a0",
    "idna-3.22-py3-none-any.whl": "31a31af1332d71003834bba75d6ace36b5c68932a27e803d745d3fb0e78988e4",
    "multidict-7.3.0-cp314-cp314-win_amd64.whl": "b7efd22b98b11bad82850d72ca6db8926d679fc58f0ecc9c45630419ee95cd4e",
    "propcache-0.5.4-cp314-cp314-win_amd64.whl": "0a095db8e15a6020db149ecbed6461939fe74f6acaa3ae8b702a1fe8c38cd983",
    "yarl-1.25.1-cp314-cp314-win_amd64.whl": "acfa7e22aa6c6e7a5996a41d275bfa01efa7ea56ab890590280e9063e2cf5c1b"
}


def fetch(cache, verify_existing=False):
    """Only a maintainer preparing a new ZIP uses the network."""
    for name, expected in PINS.items():
        wheel = name.endswith('.whl')
        path = (cache/'wheels' if wheel else cache)/name
        if path.is_file() and not verify_existing:
            require(hashlib.sha256(path.read_bytes()).hexdigest() == expected, name)
            continue
        if wheel:
            package, version, _ = name.split('-', 2)
            with urllib.request.urlopen(f'https://pypi.org/pypi/{package}/{version}/json', timeout=45) as res:
                meta = json.load(res)
            info, = [f for f in meta['urls'] if f['filename']==name and not f['yanked']]
            url = info['url']
            require(url.startswith('https://files.pythonhosted.org/') and
                    info['digests']['sha256'] == expected, 'PyPI wheel mismatch')
        else:
            url = 'https://www.python.org/ftp/python/3.14.11/'+name
        if not path.is_file():
            path.parent.mkdir(exist_ok=True, parents=True)
            with urllib.request.urlopen(url, timeout=120) as res:
                data = res.read(32*1024*1024)
            require(hashlib.sha256(data).hexdigest() == expected, name)
            with path.open('xb') as f:
                f.write(data)
        require(hashlib.sha256(path.read_bytes()).hexdigest() == expected, name)
        print('Verified', name)


def install(cache, out):
    """Windows embedded distribution plus purelib/platlib wheels, including licenses."""
    home = out/'.venv'
    home.mkdir()
    for name, expected in PINS.items():
        wheel = name.endswith('.whl')
        path = (cache/'wheels' if wheel else cache)/name
        folder = home/'Lib/site-packages' if wheel else home/'Scripts'
        with path.open('rb') as f:
            require(hashlib.sha256(f.read()).hexdigest() == expected, name)
            f.seek(0)
            with zipfile.ZipFile(f) as z:
                require(any('license' in n.lower() for n in z.namelist()), 'Missing license')
                for entry in z.infolist():
                    key = PurePosixPath(entry.filename)
                    require(not key.is_absolute() and '..' not in key.parts and '\\' not in entry.filename
                            and ':' not in entry.filename and '.data/' not in entry.filename, entry.filename)
                    if entry.is_dir():
                        continue
                    target = folder / key
                    target.parent.mkdir(parents=True,exist_ok=True)
                    with target.open('xb') as dst:
                        dst.write(z.read(entry))
    pth = home/'Scripts/python314._pth'
    require(pth.is_file(), 'Expected Windows embedded Python path control')
    pth.write_bytes(b'python314.zip\r\n.\r\n..\\Lib\\site-packages\r\n..\\..\r\n')
    print('PASS portable runtime and',len(PINS)-1,'wheels')
