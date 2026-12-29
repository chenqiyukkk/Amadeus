"""Build the small multilingual CPU-only dictation helper from pinned upstream source."""
import os
from pathlib import Path, PurePosixPath
import shutil
import subprocess
import urllib.request
import zipfile

from compact import require, sha

REV = '96ec4d9823e9d0211944172da35f9f29134af990'
MODEL_REV = '5359861c739e955e79d9a303bcbc70fb988958b1'
MODEL = 'ggml-tiny-q5_1.bin'
PINS = {
    'whisper.cpp.zip': (f'https://codeload.github.com/ggml-org/whisper.cpp/zip/{REV}',
                        'B11E0931FC90E3186C196F2FB3845A8018A8335DB8E31FD03C559ADB2BBCE084'),
    'Whisper-MIT.txt': ('https://raw.githubusercontent.com/openai/whisper/86098128c0b4f24f0e2aa2994de830614b474227/LICENSE',
                        'B5D65A59060E68C4FF940E1EDDFA6F94B2D68FDF58ED7F4DD57721C997E35E9D'),
    MODEL: (f'https://huggingface.co/ggerganov/whisper.cpp/resolve/{MODEL_REV}/{MODEL}',
            '818710568DA3CA15689E31A743197B520007872FF9576237BDA97BD1B469C3D7')
}
HERE = Path(__file__).resolve().parent
LIBRARY = 'conversation/asr'
FILES = {'Recognize.exe', 'whisper.bin', 'Whisper-MIT.txt', 'whisper.cpp-MIT.txt'}


def prepare(cache, download=False):
    for name, (url, digest) in PINS.items():
        path = cache/name
        if download and not path.is_file():
            with urllib.request.urlopen(url,timeout=150) as r:
                data=r.read(80*1024*1024)
            require(sha(data)==digest, name)
            with path.open('xb') as f:
                f.write(data)
        require(sha(path.read_bytes())==digest, name)


def build(cache, work, out):
    prepare(cache)
    work.mkdir(exist_ok=False)
    cmake = os.environ.get('CMAKE_BIN') or shutil.which('cmake')
    if not cmake:
        vs=Path(os.environ['ProgramFiles'])/'Microsoft Visual Studio'
        cmake=next(reversed(sorted(vs.glob('*/*/Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe'))))
    upstream = work/'whisper'
    with zipfile.ZipFile(cache/'whisper.cpp.zip') as z:
        for item in z.infolist():
            name = PurePosixPath(item.filename)
            require(name.parts[0]=='whisper.cpp-'+REV and '..' not in name.parts
                    and '\\' not in item.filename and ':' not in item.filename,'Invalid input')
            if item.is_dir() or len(name.parts)<2:
                continue
            if name.parts[1] not in ('include','cmake','src','ggml','CMakeLists.txt','LICENSE','whisper.pc.in'):
                continue
            target = upstream.joinpath(*name.parts[1:])
            target.parent.mkdir(exist_ok=True,parents=True)
            with target.open('xb') as f:
                payload = z.read(item)
                # Upstream diagnostics otherwise embed the absolute MSVC build path.
                if target.suffix in ('.c','.cpp','.h','.hpp'):
                    relative = target.relative_to(upstream).as_posix().encode('ascii')
                    payload = payload.replace(b'__FILE__', b'"'+relative+b'"')
                f.write(payload)
    for file in ('Recognize.cpp','CMakeLists.txt'):
        shutil.copyfile(HERE/file, work/file)
    subprocess.run([cmake,'-S','.', '-B','b','-A','x64'],cwd=work,check=True)
    subprocess.run([cmake,'--build','b','--target','Recognize','--config','Release','--parallel','1','--','/nodeReuse:false'],
                   cwd=work,check=True)
    lib = out/LIBRARY
    lib.mkdir(parents=True,exist_ok=False)
    shutil.copyfile(work/'b/Release/Recognize.exe',lib/'Recognize.exe')
    shutil.copyfile(cache/MODEL,lib/'whisper.bin')
    shutil.copyfile(cache/'Whisper-MIT.txt',lib/'Whisper-MIT.txt')
    shutil.copyfile(upstream/'LICENSE',lib/'whisper.cpp-MIT.txt')
    return sha((lib/'Recognize.exe').read_bytes())
