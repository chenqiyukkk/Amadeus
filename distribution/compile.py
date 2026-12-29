"""Build detached binaries, never install into the source tree."""
import os
from pathlib import Path
import shutil
import subprocess
import sys

from compact import require

BIN = ('Amadeus.build', 'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll',
       'WebView2Loader.dll', 'WebView2-LICENSE.txt', 'WebView2-NOTICE.txt',
       'Amadeus.Actions.dll', 'Amadeus.Desktop.exe')


def build(root, target, output):
    require((target/'desktop/EnsembleCatalog.cs').is_file(), 'Generate the portable actor pins first')
    files = subprocess.check_output(['git', 'ls-files', '-z'], cwd=root).decode('utf8').split('\0')
    require('desktop/Program.cs' in files and 'integration/ProductEntry.cs' in files, 'Use a source checkout')
    for name in sorted(set(files) | {'distribution/PortableSpeech.cs'}):
        if not name.startswith(('desktop/', 'system-actions/', 'desktop-orbit/', 'launcher-v1/',
                                'integration/', 'distribution/')):
            continue
        if not name or name=='desktop/EnsembleCatalog.cs' or not name.endswith(('.cs','.ps1','.manifest','.py','.js','.in','.css','.json','.html')):
            continue
        dst = target/name
        dst.parent.mkdir(parents=True, exist_ok=True)
        require(not (root/name).is_symlink(), name)
        shutil.copyfile(root/name, dst)
    sdk = Path('desktop/.cache/WebView2.1.0.3537.50.nupkg')
    if (root/sdk).is_file():
        (target/sdk).parent.mkdir(exist_ok=True)
        shutil.copyfile(root/sdk, target/sdk)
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
