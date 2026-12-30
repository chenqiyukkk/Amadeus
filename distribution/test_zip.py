"""Maintainer check of a freshly BUILT archive in an empty, disposable local folder."""
import argparse
import hashlib
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import subprocess
import zipfile

from compact import require
from content import ROOT
from package import check


def unpack(archive, destination, expected):
    require(re.fullmatch('[0-9a-fA-F]{64}', expected), 'Expected SHA-256 is required')
    destination.mkdir(parents=True, exist_ok=False)
    with archive.open('rb') as stream:
        require(hashlib.file_digest(stream,'sha256').hexdigest()==expected.lower(), 'ZIP hash mismatch')
        stream.seek(0)
        with zipfile.ZipFile(stream) as z:
            for member in z.infolist():
                path=PurePosixPath(member.filename)
                require(len(path.parts)>=2 and path.parts[0]=='Amadeus' and
                        all(re.fullmatch('[a-zA-Z0-9_.+-]+',p) and p not in ('.','..')
                            for p in path.parts), 'Unexpected path')
                output=destination/path
                output.parent.mkdir(parents=True,exist_ok=True)
                with z.open(member) as src, output.open('xb') as dst:
                    shutil.copyfileobj(src,dst,1024*1024)
    return destination/'Amadeus'


def test(out):
    # No system Python, user-site packages, keys, port or model settings inherited.
    env={k:os.environ[k] for k in ('SystemRoot','SystemDrive','WINDIR','TEMP','TMP',
                                  'PROGRAMFILES','PROGRAMFILES(X86)',
                                  'PROGRAMDATA','COMSPEC','PATHEXT','USERNAME','USERDOMAIN',
                                  'PROCESSOR_ARCHITECTURE','NUMBER_OF_PROCESSORS') if k in os.environ}
    win=Path(env['SystemRoot'])
    profile=out.parent/'test-profile'
    for key, folder in [('USERPROFILE',profile),('LOCALAPPDATA',profile/'AppData/Local'),
                        ('APPDATA',profile/'AppData/Roaming')]:
        folder.mkdir(parents=True,exist_ok=True)
        env[key]=str(folder)
    env.update(PATH=os.pathsep.join(map(str,[win/'System32',win,win/'System32/WindowsPowerShell/v1.0'])),
               PYTHONPATH='Z:\\invalid',PYTHONHOME='Z:\\invalid',PYTHONNOUSERSITE='1')
    # Keep the application folder independent of the launch working directory.
    def run(*argv, timeout=300):
        child = subprocess.run(argv, env=env, cwd=out.parent, check=True,timeout=timeout,
                               stdout=subprocess.PIPE, creationflags=subprocess.CREATE_NO_WINDOW)
        if child.stdout:
            print(child.stdout.decode('utf-8', errors='replace').strip())
        return child
    python=out/'.venv/Scripts/python.exe'
    run(python,'-B','-X','utf8','-c',
        'import sys,aiohttp,sqlite3,ssl;from integration import service,manual_speech;'
        'from conversation import private_ai,server,speech_input;'
        'assert sys.flags.isolated and speech_input.manual_ready();'
        'print("PASS isolated",sys.version.split()[0],aiohttp.__version__,sqlite3.sqlite_version)')
    run(out/'Amadeus.exe','--verify-experience',timeout=480)
    log=(out/'integration/test-output/native-experience.txt').read_text('utf-8-sig')
    for marker in ('PASS spin reaches the back view','PASS release greeting available ja-JP',
                   'PASS release greeting available zh-CN','PASS isolated native experience'):
        require(marker in log, marker)
    require(' FAIL ' not in log, 'Host check failed')
    print('PASS launcher and isolated desktop:', log.count(' PASS '),'checkpoints')
    helper=out/'desktop/diagnostics'
    helper.mkdir()
    tester=helper/'Voice.exe'
    run(win/'Microsoft.NET/Framework64/v4.0.30319/csc.exe','/nologo','/target:exe',
        '/platform:x64','/optimize+','/codepage:65001','/r:System.Web.Extensions.dll',
        '/out:'+str(tester),ROOT/'distribution/CheckSpeech.cs')
    run(tester,'--without-voice')
    run(python,'-B','-X','utf8',ROOT/'distribution/test_input.py',out,timeout=210)
    # Negative controls apply ONLY to this scratch extraction and are reverted.
    # With a pinned release pair the source-tree .build receipt is not trusted.
    # Change the assembly bytes, keeping the PE readable, to exercise that pin.
    host=out/'desktop/bin/Amadeus.Actions.dll'
    prior=host.read_bytes()
    try:
        host.write_bytes(prior+b'QA')
        start=subprocess.run([out/'Amadeus.exe','--verify-experience'], env=env, cwd=out.parent,
                             timeout=20, creationflags=subprocess.CREATE_NO_WINDOW)
        require(start.returncode==5, 'Expected the launcher to reject a mismatched assembly')
        print('PASS mismatched assembly rejected',start.returncode)
    finally:
        host.write_bytes(prior)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('archive',type=Path)
    parser.add_argument('destination',type=Path)
    parser.add_argument('sha256')
    source=parser.add_mutually_exclusive_group(required=True)
    source.add_argument('--cache',type=Path,help='Original wheel and whisper.cpp cache for a full build')
    source.add_argument('--reuse-12',action='store_true',help='Check the pinned .12 Python and ASR files offline')
    args=parser.parse_args()
    out=unpack(args.archive.absolute(),args.destination.absolute(),args.sha256)
    check(out,args.cache)
    test(out)


if __name__=='__main__':
    main()
