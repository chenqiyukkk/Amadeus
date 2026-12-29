"""Run the complete non-interactive QA suite from any working directory."""
import argparse
from pathlib import Path
import subprocess
import sys

HERE = Path(__file__).resolve().parent
STEPS = ('test_audit.py','probe.py','entry/check.py','entry/test_profiles.py','compile_only.py','readability.py',
         'chat/run.py','chat/run.py --recovery','chat/run.py --integration','orbit/run.py','orbit/v3.py',
         'recovery/run.py','expiry.py','evidence.py','integrated.py --v2','integrated.py','film.ps1','performance.py','audit.py')


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('--strict',action='store_true',help='also require coherent reports, motion and ordinary desktop evidence')
    strict = cli.parse_args().strict
    result = {}
    for name in STEPS:
        print('\n---',name,'---',flush=True)
        script,*flags=name.split()
        args=[sys.executable,'-I','-B','-S',HERE/script,*flags]
        if script=='entry/check.py':
            args.append('--report-integrity')
        if script=='film.ps1':
            args=['pwsh','-NoProfile','-File',HERE/script]
        if strict and script in ('entry/check.py','chat/run.py','orbit/run.py','orbit/v3.py','audit.py','readability.py','recovery/run.py','expiry.py'):
            args.append('--strict')
        try:
            code=subprocess.run(args,cwd=HERE,stdin=subprocess.DEVNULL,timeout=60).returncode
        except (OSError,subprocess.TimeoutExpired):
            code=2
        result[name]=code if code in (0,1) else 2
    print('\nResults',result)
    print('Isolated probes and log review only. User-operated desktop acceptance remains separate.')
    return max(result.values())


if __name__=='__main__':
    sys.exit(main())
