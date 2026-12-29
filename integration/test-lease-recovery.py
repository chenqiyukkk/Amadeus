"""Run from integration with python -IBS test-lease-recovery.py (Windows, PowerShell 7).
Only the evidence file is written (--memory-only skips it). No executable, assembly, helper script or temporary
source is placed on disk. Exit 0 = pass, 1 = failed case, 2 = review code/dependency.
"""
import base64
import hashlib
import os
from pathlib import Path
import re
import stat
import subprocess
import sys

HERE = Path(__file__).absolute().parent
ROOT = HERE.parent
GENERATED = ROOT / "desktop" / "OrbitV2.g.cs"
REVIEW = ROOT / "desktop" / "OrbitReview.cs"
FIXTURE = HERE / "LeaseRecoveryFixture.cs"
REPORT = HERE / "test-output" / "lease-recovery.txt"
# Pin only the reviewed code that will execute. Unrelated generated UI may change.
PRODUCTION_HASH = "18f01e48f9cabfa2d91d9aa8324dde8e53e40aeabce095c2ffd74c31858d479f"
FIXTURE_HASH = "ccc3763a5a8c31bd9e656640b618489a486dbf6d353c95c603113f09013259c1"
DRIFT_HASH = "21cf98cab47a75d6c1169b03b9e1271afaa04ec293af0b8f830102b378d9f6cb"

# PowerShell 7 hosts the compiler. No Add-Type/CodeDOM disk staging or WinForms.
HOST = r"""
$ErrorActionPreference = 'Stop'
[Console]::InputEncoding = [Text.UTF8Encoding]::new($false)
$source = [Console]::In.ReadToEnd()
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse))
$needed = 'System.Private.CoreLib','System.Runtime','System.Collections','System.Drawing.Primitives','System.Runtime.InteropServices'
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach($path in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split(';')) {
    if ([IO.Path]::GetFileNameWithoutExtension($path) -in $needed) {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)
    }
})
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$unit = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('LeaseRecoveryOnly',$trees,$refs,$options)
$buffer = [IO.MemoryStream]::new()
$result = $unit.Emit($buffer)
if (!$result.Success) {
    foreach($d in $result.Diagnostics) { if ($d.Severity -eq 'Error') { [Console]::WriteLine($d.ToString()) } }
    exit 2
}
$memory = [Reflection.Assembly]::Load($buffer.ToArray())
$method = $memory.GetType('Amadeus.OrbitV2.RecoveryFixture').GetMethod('Run')
[Console]::WriteLine($method.Invoke($null,$null))
"""


def checked(path, new=False):
    if not path.is_relative_to(ROOT):
        raise ValueError("outside project")
    probe = ROOT
    for part in path.relative_to(ROOT).parts:
        probe = probe / part
        try:
            item = probe.lstat()
        except FileNotFoundError:
            if new and probe == path:
                return path
            raise
        if stat.S_ISLNK(item.st_mode) or getattr(item, "st_file_attributes", 0) & 0x400:
            raise ValueError("redirect")
    if not stat.S_ISREG(item.st_mode) or item.st_nlink != 1 or item.st_size > 1_000_000:
        raise ValueError("unexpected input")
    return path


def digest(value):
    return hashlib.sha256(value.encode("utf-8")).hexdigest()


def extract(generated):
    def unit(name):
        marker = "// Source: desktop-orbit/orbit-v2/" + name + ".cs\n"
        if generated.count(marker) != 1:
            raise ValueError("unit changed")
        return generated.split(marker)[1].split("\n// Source: ")[0].rstrip() + "\n"

    lease, separator, removed = unit("WallpaperLease").partition('        [DllImport(')
    if not separator or 'static extern' not in removed:
        raise ValueError("missing bindings boundary")
    theme = unit("OrbitTheme")
    flags = theme[theme.index("        internal bool Enabled {"):theme.index("        internal IntPtr[] Handles")]
    # Keep the production branches byte-for-byte, including confirmation before
    # a catalog commit. Only the state and external collaborators are doubles.
    methods = theme[theme.index("        void Leave(int index,long now)"):]
    bridge = ("namespace Amadeus.OrbitV2\n{\n    using System;\n    using System.Drawing;\n"
              "    internal sealed partial class OrbitTheme\n    {\n" + flags + methods)
    result = unit("OrbitLayout") + unit("OrbitMotion") + lease + "    }\n}\n" + bridge
    return result


def extract_drift(review):
    """Run the real v3 guard, adapter and input code with v2's synthetic Win32 calls."""
    code, marker, end = review.partition("// <orbit-v3-generated>\n")
    if not marker or not end.endswith("// </orbit-v3-generated>\n"):
        raise ValueError("missing drift block")
    generated = end.removesuffix("// </orbit-v3-generated>\n")

    def unit(name):
        marker = "// Source: desktop-orbit/orbit-v3/" + name + ".cs\n"
        if generated.count(marker) != 1:
            raise ValueError("drift unit changed")
        return generated.split(marker)[1].split("\n// Source: ")[0].rstrip() + "\n"

    theme = unit("DriftTheme")
    def between(start, stop):
        at = theme.index("        " + start)
        return theme[at:theme.index("        " + stop, at)]

    bridge = ("namespace Amadeus.OrbitV3\n{\n    using System;\n    using System.Drawing;\n"
              "    internal sealed partial class DriftTheme\n    {\n" +
              between("int sizeDip", "long observed") +
              between("CurrentStyle style=", "internal IntPtr[] Handles") +
              between("internal void ConfigureMotion", "internal void Disable()") +
              between("internal void Suspend()", "public void Dispose()") +
              between("void Look(", "void Paint(") +
              theme[theme.index("        void Leave(int index,long now)"):])
    return unit("DriftLayout") + unit("DriftMotion") + unit("DriftGuard") + unit("HostCover") + bridge


def run(memory_only=False):
    raw = checked(GENERATED).read_bytes()
    review = checked(REVIEW).read_bytes()
    production = extract(raw.decode("utf-8-sig").replace("\r\n", "\n"))
    drift = extract_drift(review.decode("utf-8-sig").replace("\r\n", "\n"))
    fixture = checked(FIXTURE).read_text(encoding="utf-8-sig")
    if (digest(production), digest(drift), digest(fixture)) != (PRODUCTION_HASH, DRIFT_HASH, FIXTURE_HASH):
        print("REVIEW SHA256", digest(production), digest(drift), digest(fixture))
        return 2
    program = production + "\n" + drift + "\n" + fixture
    if re.search(r"\b(?:DllImport|LibraryImport|extern|unsafe|dynamic|__arglist)\b|"
                 r"System\.(?:IO|Windows|Diagnostics|Net|Reflection|Threading)\b|Marshal\.(?!SizeOf\b)",
                 program):
        raise ValueError("disallowed bridge")
    system = os.environ["SystemRoot"]
    pwsh = Path(os.environ["ProgramFiles"]) / "PowerShell" / "7" / "pwsh.exe"
    env = dict(SystemRoot=system, WINDIR=system, TEMP=str(HERE), TMP=str(HERE),
               POWERSHELL_TELEMETRY_OPTOUT="1", DOTNET_CLI_TELEMETRY_OPTOUT="1",
               PSModuleAnalysisCachePath="NUL")
    command = base64.b64encode(HOST.encode("utf-16le")).decode("ascii")
    result = subprocess.run([str(pwsh), "-NoLogo", "-NoProfile", "-NonInteractive",
                             "-EncodedCommand", command], cwd=HERE, env=env, timeout=30,
                            input=program.encode("utf-8"), capture_output=True,
                            creationflags=subprocess.CREATE_NO_WINDOW)
    if result.returncode:
        diagnostics = re.findall(rb"\(\d+,\d+\): error CS\d+[^\r\n]*", result.stdout)
        print("REVIEW memory compiler", result.returncode,
              b"\n".join(diagnostics[:6]).decode("ascii", "replace"))
        return 2
    lines = result.stdout.decode("ascii").splitlines()
    failures = sum(line.startswith("FAIL ") for line in lines)
    if (len(lines) < 2 or lines[-1] != f"RESULT cases={len(lines)-1} failed={failures}"
            or not all(s.startswith(("PASS ", "FAIL ")) for s in lines[:-1])):
        raise ValueError("unexpected result")
    if raw != checked(GENERATED).read_bytes() or review != checked(REVIEW).read_bytes():
        raise ValueError("source changed during execution")
    evidence = [
        "python -IBS test-lease-recovery.py (integration)",
        "desktop/OrbitV2.g.cs sha256=" + hashlib.sha256(raw).hexdigest(),
        "desktop/OrbitReview.cs sha256=" + hashlib.sha256(review).hexdigest(),
        "reviewed production subset sha256=" + PRODUCTION_HASH,
        "reviewed v3 production subset sha256=" + DRIFT_HASH,
        "integration/LeaseRecoveryFixture.cs sha256=" + FIXTURE_HASH,
        "C#5 in-memory only. No native bindings, real desktop, UI, input, catalog or display API.",
        "Real WallpaperLease, OrbitLayout, OrbitMotion and OrbitTheme input methods.",
        "Real HostCover, DriftGuard, DriftLayout, DriftMotion and DriftTheme input and withdrawal methods.",
        "events=EmergencyDetach callbacks; queries=synthetic display reads; pass=transparent write.",
        "unchanged=API returned success without effect; input-normal accepts one synthetic catalog callback.",
    ] + lines
    if not memory_only:
        checked(REPORT, new=True).write_text("\n".join(evidence) + "\n", encoding="ascii")
    print("\n".join(lines))
    return int(bool(failures))


if __name__ == "__main__":
    try:
        if sys.argv[1:] not in ([], ["--memory-only"]):
            raise ValueError("unexpected arguments")
        sys.exit(run("--memory-only" in sys.argv))
    except (ValueError, KeyError, OSError, subprocess.SubprocessError) as error:
        print("REVIEW source, dependency or fixture contract", type(error).__name__)
        sys.exit(2)
