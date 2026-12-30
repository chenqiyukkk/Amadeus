"""Build detached binaries, never install into the source tree."""
import os
from pathlib import Path
import shutil
import subprocess
import sys

from compact import require, sha

BIN = ('Amadeus.build', 'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll',
       'WebView2Loader.dll', 'WebView2-LICENSE.txt', 'WebView2-NOTICE.txt',
       'Amadeus.Actions.dll', 'Amadeus.Desktop.exe')
SDK = Path('desktop/.cache/WebView2.1.0.3537.50.nupkg')
SDK_SHA = '5EA526BBD728ADDA0DA4D31219267E96460494A427E4894C4E09D9F320F4B9AA'


def inputs(root):
    """The same explicit source set feeds compilation and the offline build receipt."""
    files = subprocess.check_output(['git', 'ls-files', '-z'], cwd=root).decode('utf8').split('\0')
    require('desktop/Program.cs' in files and 'integration/ProductEntry.cs' in files, 'Use a source checkout')
    for name in sorted(files):
        if name != 'distribution/PortableSpeech.cs' and not name.startswith(
                ('desktop/', 'system-actions/', 'desktop-orbit/', 'launcher-v1/', 'integration/')):
            continue
        if not name.endswith(('.cs','.ps1','.manifest','.py','.js','.in','.css','.json','.html')):
            continue
        require(not (root/name).is_symlink(), name)
        yield name


def build(root, target, output, *, sdk=None):
    require((target/'desktop/EnsembleCatalog.cs').is_file(), 'Generate the portable actor pins first')
    for name in inputs(root):
        if name=='desktop/EnsembleCatalog.cs':
            continue
        dst = target/name
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(root/name, dst)
    if sdk is not None or (root/SDK).is_file():
        package = (sdk if sdk is not None else root/SDK).read_bytes()
        require(sha(package)==SDK_SHA, 'WebView2 SDK mismatch')
        (target/SDK).parent.mkdir(exist_ok=True)
        (target/SDK).write_bytes(package)
    def call(script, *args):
        subprocess.run(['pwsh','-NoProfile','-NonInteractive','-File',str(target/script),*args],
                       cwd=target, env=dict(os.environ, PYTHONDONTWRITEBYTECODE='1'), check=True)
    call('desktop/build.ps1','-CompileOnly','-PortableStage')
    build_dir = target/'desktop/.cache/portable-bin'
    require(set(p.name for p in build_dir.iterdir()) == set(BIN), 'Host artifact set mismatch')
    for name in BIN:
        shutil.copyfile(build_dir/name, target/'desktop/bin'/name)
    call('launcher-v1/art/Build-Icon.ps1')
    call('integration/build-product.ps1','-Portable')
    (output/'desktop/bin').mkdir(parents=True,exist_ok=False)
    for name in BIN:
        shutil.copyfile(build_dir/name,output/'desktop/bin'/name)
    shutil.copyfile(target/'integration/test-output/launcher-build/Amadeus.exe',output/'Amadeus.exe')


if __name__ == '__main__':
    build(Path(__file__).resolve().parents[1],Path(sys.argv[1]).resolve(),Path(sys.argv[2]).resolve())
