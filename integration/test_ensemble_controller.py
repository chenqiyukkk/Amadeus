"""Compile the production command path with an in-memory renderer and sound sink.

No WebView, actor files, microphone, speakers, provider or user profile are opened.
For actual renderer timing, also run the staged WebView experience checks.
"""
import importlib.util
import os
from pathlib import Path
import subprocess
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
HOST = ROOT / "desktop"


def read(name):
    return (HOST / (name + ".cs")).read_text("utf-8-sig")


def segment(name, start, stop):
    source = read(name)
    a = source.index(start)
    return source[a:source.index(stop, a)]


def harness():
    # Compile exactly the native methods that interpret a submitted command.
    # Unknown input falls through to a counter instead of the real provider.
    state = segment("Conversation", "    internal sealed class State", "    internal sealed class Conversation")
    chat = segment("NativeChat", "    internal sealed partial class ChatBook", "    // Clear material adapter")
    ambient = segment("AmbientLines", "    internal sealed class AmbientSchedule", "    internal static class AmbientDesktop")
    prompt = segment("WallpaperMode", "        async Task SubmitPrompt(", '            if (Program.Local && (demoText == "演示收纳"')
    cue = segment("AmbientPlayback", "        State cueFrame;", "        State ambientLine;")
    menu = segment("NativeDesktop", "        static ToolStripMenuItem LibraryBranch(", "        void QueueLibrary(")
    menu += segment("NativeDesktop", "        void FillActionLibrary(", "        void AddActionLibrary(")
    return "\n".join((
        "using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text;",
        "using System.Windows.Forms;",
        "using System.Text.RegularExpressions; using System.Threading.Tasks; using System.Web.Script.Serialization;",
        "namespace Amadeus {", state, chat, ambient, "internal sealed partial class ControlWindow {",
        "partial void StopCompanionAudio();", menu, cue, prompt,
        '    Unhandled++; LastTrial=RequestedSpeechLocale(text); FinishNative("mock", "未匹配"); }', "}", "}"))


def phrases():
    loader = importlib.util.spec_from_file_location("gesture_catalog", ROOT / "conversation/gestures.py")
    catalog = importlib.util.module_from_spec(loader)
    loader.loader.exec_module(catalog)
    # Use the entire command catalogue; include the exact expected bilingual
    # speech key so substituting a similar action cannot pass by accident.
    for name, spec in catalog.GESTURES.items():
        yield "\t".join((name, spec.group, spec.label, str(spec.ms), spec.commands,
                         spec.questions, spec.zh, spec.ja))


class NativeEnsemble(unittest.TestCase):
    def test_native_actions(self):
        compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        with tempfile.TemporaryDirectory(prefix="ensemble-") as tmp:
            stage = Path(tmp)
            (stage / "Native.cs").write_text(harness(), "utf-8")
            (stage / "CompanionSpeech.cs").write_text(read("CompanionSpeech"), "utf-8")
            (stage / "actions.tsv").write_text("\n".join(phrases()), "utf-8")
            command = [compiler, "/nologo", "/target:exe", "/platform:x64", "/codepage:65001",
                       "/langversion:5", "/optimize+", "/warn:0", "/out:Actions.exe", "/r:System.Web.Extensions.dll",
                       "/r:System.Windows.Forms.dll", "/r:System.Drawing.dll",
                       "Native.cs", "CompanionSpeech.cs", HOST / "CompanionRoutine.cs",
                       ROOT / "integration/EnsembleChecks.cs"]
            for args in (command, [stage / "Actions.exe"]):
                result = subprocess.run(args, cwd=stage, stdin=subprocess.DEVNULL, capture_output=True, timeout=50,
                                        creationflags=subprocess.CREATE_NO_WINDOW)
                log = (result.stdout + result.stderr).decode("utf-8", errors="replace")
                self.assertEqual(result.returncode, 0, log[:2700])
                if log.strip():
                    print(log.rstrip())


if __name__ == "__main__":
    unittest.main()
