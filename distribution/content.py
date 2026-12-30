"""Select reviewed program files and exact, licensed runtime assets."""
import json
from pathlib import Path
import re
import runpy
import recognition

from compact import ENSEMBLE, require, sha

ROOT = Path(__file__).resolve().parents[1]
QA = runpy.run_path(str(ROOT/'avatar/offline-stage/production/atelier12/qa/verify_release.py'))
Folder = QA['Folder']
ASSETS = json.loads((ROOT/'distribution/assets.json').read_bytes())
INSTALLERS = {'Install-Voice.cmd', 'Install-Voice.ps1'}
MISC = {
    'integration/verify-private-child.py', 'integration/manual_speech.py', 'conversation/speech_input.py',
    'conversation/companion_lines.tsv', 'memory/__init__.py', 'desktop/pickup.js', 'desktop/wallpaper/hover.js',
    'desktop/placeholder.html', 'integration/voice-acceptance/listen.html',
    *(ENSEMBLE+'/'+p for p in ('actions.json','cues.js','gestures.json'))
}


def sources():
    # Reuse the launcher's exact file requirements. Never expand a cache directory.
    checks = (ROOT/'launcher-v1/src/Checks.cs').read_text('utf-8-sig')
    groups = [QA['found'](group + r'\s*=\s*{(.*?)};', checks) for group in ('Resources','Service')]
    names = {s.replace('\\','/') for group in groups for s in re.findall(r'@"([^"]+)"',group)}
    require(len(names)==32, 'Re-review launcher dependencies')
    return (names | MISC | INSTALLERS) - ASSETS.keys()


def source_path(name):
    return ROOT/'distribution'/name if name in INSTALLERS else ROOT/name


def source_bytes(name, output):
    if name=='conversation/speech_input.py':
        engine=sha((output/recognition.LIBRARY/'Recognize.exe').read_bytes())
        model=recognition.PINS[recognition.MODEL][1]
        body=(ROOT/'distribution/local_input.py').read_bytes()
        require(body.count(b'@ENGINE@')==body.count(b'@MODEL@')==1,'Dictation pin layout')
        return body.replace(b'@ENGINE@',engine.encode()).replace(b'@MODEL@',model.encode())
    return source_path(name).read_bytes()


def stage(media, output):
    for name in sorted(sources()):
        src = source_path(name)
        require(src.is_file() and not src.is_symlink(), name)
        save(output, name, source_bytes(name,output))
    expected = set(QA['FALLBACK']) | {
        'avatar/kurisu2d/settings-classic.png', 'avatar/kurisu2d/settings-classic-portrait.png',
        'avatar/kurisu2d/settings-full.png', 'art-review/Kurisu-2D/portrait/front.png',
        *(ENSEMBLE+'/'+p for p in ('gestures-classic.png','gestures-lab.png','gestures-motion.pak'))}
    for name in sorted(expected):
        raw = media.blob(name, 32*1024*1024)
        require(sha(raw)==ASSETS[name], 'Wrong actor asset: '+name)
        save(output, name, raw)
    class Takes:
        def text(self, name):
            return (ROOT/name).read_text('utf-8-sig')
        def blob(self, name, limit):
            raw = media.blob(name,limit)
            require(sha(raw)==ASSETS[name], 'Wrong voice: '+name)
            expected.add(name)
            save(output, name, raw)
            return raw
    QA['voices'](Takes())
    require(expected==set(ASSETS), 'Unreviewed media entry')
    print('PASS', len(expected), 'authorized files including 474 voice takes and', len(sources()),'program resources')


def save(output, name, data):
    target = output/name
    target.parent.mkdir(exist_ok=True,parents=True)
    with target.open('xb') as f:
        f.write(data)
