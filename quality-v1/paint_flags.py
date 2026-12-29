"""Probe WinForms style defaults and same-process buffer reuse on synthetic data only."""
import os,sys,tempfile
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from probe import HERE,child
def run(folder):
    csc=Path(os.environ['SystemRoot'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    status=child(folder,[csc,'/nologo','/noconfig','/codepage:65001','/r:System.dll,System.Windows.Forms.dll,System.Drawing.dll',
                         '/out:Flags.exe',HERE/'PaintFlags.cs'])
    return 2 if status or child(folder,[folder/'Flags.exe']) else 0
with tempfile.TemporaryDirectory(dir=HERE,prefix='paint-') as temp:
    sys.exit(run(Path(temp)))
