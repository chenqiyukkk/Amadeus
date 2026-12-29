"""Isolated production-fragment probes. No live desktop, service or conversation input."""
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
from tempfile import TemporaryDirectory

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
PINS = {
    "routing": {"7682e63af4762573dcfc48f6f88b58d4c182f57264c8280c19843b5654833ceb"},
    "recovery": {"81f6368bfd6c74d43ae15d8bbc381dad694c78043d2e6013fd768d3b076d7f63"},
    "host": {"30c0ec615ac3b53556ec74d49ebe4d2fb8c9d3ee6256402c888e7748da23d998"},
    "mock": {"bc2429c7824be0197d17db7bad58bd0076b39048032c360d646d41c1769dca98"},
    "avatar": {
        "af3d2bfcb6c56df16765d91e6c1bf38e117221b0a88e7db7b6608d4d827fbd49",
        "2aba28e647429939ea47ae72436e9f5661d0394c17eb1a33a884b793a39359be",
        "2f87af18aa57ba6de0196b7558bf5311df2422cd25fb368e932b59f1747fcae5",
    },
}


def raw(relative):
    path = ROOT / relative
    if path.resolve() != path or path.stat().st_size > 64 * 1024 * 1024:
        raise ValueError("non-project or oversized source")
    return path.read_bytes()


def source(relative):
    return raw(relative).decode("utf-8-sig").replace("\r\n", "\n")


def between(s, start, end):
    a = s.index(start)
    return s[a:s.index(end, a + len(start))]


def block(s, head):
    """Reviewed blocks end with a brace at the exact starting indentation."""
    start = re.search(r"^( *)" + re.escape(head), s, re.M)
    if start is None:
        raise ValueError("source changed")
    return between(s[start.start():], head, "\n" + start[1] + "}\n") + "\n}"


def host_parts():
    native = source("desktop/NativeDesktop.cs")
    chat = source("desktop/NativeChat.cs")
    prompt = source("desktop/WallpaperMode.cs")
    chrome = source("desktop/DesktopChrome.cs")
    interaction = source("desktop/NativeInteraction.cs")
    orbit = source("desktop/DesktopOrbit.cs")
    invite = source("desktop/NativeInvite.cs")
    poll = block(chrome, "void PollChrome()")
    wiring = re.search(r"new NativeInvite\(Summon,\s*(DesktopLook|ActorLook)(,\s*TapActor)?\)", interaction)
    # Simulate the enabled, live-pill branch only. Check dispatch order before
    # replaying it. Never include the welcome marker probe, UI or any OS call.
    if not (poll.index("PlaceChrome(show,") < poll.index("Point icon;")
            and "invite.Update(" in block(chrome, "void PlaceChrome(")
            and "Feedback(p);" in block(invite, "internal void Update(")
            and wiring and 'SendLook("actor",' in interaction and 'SendLook("shelf",' in interaction
            and "ResumeRequests(show);" in poll
            and "explain,card,deliberate)" in interaction):
        raise ValueError("review hover wiring")
    return {
        "CHATBOOK": block(chat, "internal sealed class ChatBook"),
        "CANCELS": block(prompt, "internal static bool CancelsDraft("),
        "DISCARD": block(prompt, "internal void Discard()"),
        "BLUR": between(chat, "Deactivate +=", "\n"),
        "TEXTCHANGED": between(chat, "Draft.TextChanged +=", "\n"),
        "SNAPSHOT": between(chrome, "if(nativeChat!=null && nativeChat.Expanded && !nativeChat.Visible && parkedVersion<0)", "string next="),
        "ROUND": between(chat, "int P(int dip)", "\n"),
        "PLACEMENT": block(chat, "Rectangle Placement("),
        "REVEAL": block(chat, "internal void Reveal("),
        "PARK": block(chat, "internal void Park()"),
        "CONCEAL": block(chat, "internal void Conceal()"),
        "KEY": block(chat, "protected override bool ProcessCmdKey("),
        "LATEST": between(chat, "internal void Latest()", "\n"),
        "PLACE": between(chrome, "if(nativeChat!=null && nativeChat.Expanded)", "bool showingChat="),
        "RETAIN": between(block(interaction, "void CloseInteraction("), "if(nativeChat!=null)", "if(chatBook.Pending)"),
        "MATCH": block(native, "static bool SameCardTarget("),
        "BEGINTRANSFER": block(interaction, "void BeginCardTransfer("),
        "COMMITTRANSFER": block(interaction, "void CommitCardTransfer("),
        "SHELF": between(block(interaction, "async void OpenShelf()"), "if(nativeChat!=null)", "if(shelf==null)"),
        "QUEUE": block(interaction, "if(deliberate && desktopVisibility!=null"),
        "RESUME": block(orbit, "void ResumeRequests("),
        "NEAR": block(invite, "static bool NearActor("),
        "BODY": block(invite, "static Rectangle BodyArea("),
        "BODYFEEDBACK": block(invite, "bool BodyFeedback("),
        "CLICK": block(invite, "void Click(Pill source)"),
        "WIRE": "hover=" + wiring[1] + ";" + ("tap=TapActor;" if wiring[2] else ""),
        "FEEDBACK": block(invite, "void Feedback("),
        "LEAVE": block(invite, "void Leave()"),
        "WITHIN": block(invite, "bool WithinClick()"),
        "ICON": between(poll, "Point icon;", "\n            } catch("),
    }


def mock_parts():
    brain = source("conversation/brain.py")
    proposals = source("conversation/proposals.py")
    # No aiohttp, API class, credentials, memory, voice, files or transport.
    return {
        "phrases": source("conversation/fixed_lines.py"),
        "intent": between(proposals, "def empty_intent(", "def intent_schema(")
        + between(proposals, "def mock_intent(", "def host_request("),
        "mock": between(brain, "ACTIONS =", "RESPONSES_URL =")
        + between(brain, "def validate_pair(", "def request_body("),
    }


def avatar_parts(bundle=None):
    if bundle is None:
        bundle = source("avatar/kurisu2d/bundle.js")
    attention = block(bundle, "function makeAttention(")
    return {
        "bridge": source("desktop/bridge.js"),
        "math": between(bundle, "const clamp=x=>", "const fire="),
        "attention": attention,
    }


def integrations():
    """Read-only evidence about a cold native session. Never launch Stage or load a bundle."""
    stage = source("desktop/Stage.cs")
    chat, glass = source("desktop/NativeChat.cs"), source("desktop/DesktopGlass.cs")
    checks = {}
    checks["design-wiring"] = (
        "new ClearChat(Draft)" in chat and "var scene = DesktopGlass.ClearScene;" in chat
        and "view.SetScene(" in chat and "GlassStyle.Clear" in chat
        and "KeyValuePair<Rectangle,Bitmap> ClearScene" in glass
        and "Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File" in source("desktop/build.ps1"))
    # Host folds these namespaces into two compilation units. Account only for
    # the two reviewed adaptations, keeping all other text exact.
    for name in ("ClearChat", "ClearTranscript", "Glyph", "GlassSurface", "ReadingField"):
        target = glass if name in ("GlassSurface", "ReadingField") else chat
        unit = source("design-system-v2/native/" + name + ".cs")
        unit = unit[unit.index("namespace Amadeus.ClearUI"):].strip()
        if name == "ClearChat":
            unit = unit.replace("Cursor=Cursors.Hand;", "Cursor=DesktopChrome.Pointer;")
        if name == "GlassSurface":
            unit = (unit.replace("bool preblurred=false) {", "bool preblurred=false,float radiusDip=Corner) {")
                    .replace("Math.Min(Corner*.72", "Math.Min(radiusDip*.72")
                    .replace("DrawRim(g,card.Size,Scale,Style);", "DrawRim(g,card.Size,Scale,Style,radiusDip);")
                    .replace("DrawRim(Graphics g,Size size,float k,GlassStyle style) {",
                             "DrawRim(Graphics g,Size size,float k,GlassStyle style,float radiusDip=Corner) {")
                    .replace("Rounded(bounds,Corner*k-m", "Rounded(bounds,radiusDip*k-m"))
        checks["design-" + name] = unit in target
    original = raw("avatar/kurisu2d/bundle.js")
    packed = raw("desktop/actor-baked.js")
    candidate = raw("avatar/kurisu2d/perf-lab/dist/baked/bundle.js")
    oh, ph = (hashlib.sha256(b).hexdigest().upper() for b in (original, packed))
    checks["pack-routing"] = all(t in stage for t in (
        r'string art=Path.Combine(Program.Root, @"avatar\kurisu2d")',
        'string path=Path.Combine(Program.Home,"actor-baked.js");',
        'File.OpenRead(Path.Combine(art,"bundle.js"))',
        'File.OpenRead(Path.Combine(Program.Home,"bridge.js"))',
        'NativeReport.Digest(original)!=ReviewedOriginal', 'NativeReport.Digest(atlas)==ReviewedAtlas',
        'using(var atlas=MatchingAtlas(script))', '(atlas??script).CopyTo(backing);',
        'snapshot=session ?? (session=new SceneSession(art));'))
    checks["pack-original"] = ('ReviewedOriginal="' + oh + '"' in stage
                               and "original.Length!=" + str(len(original)) in stage)
    checks["pack-baked"] = ('ReviewedAtlas="' + ph + '"' in stage
                            and "atlas.Length==" + str(len(packed)) in stage and candidate == packed)
    scripts = [avatar_parts(data.decode("utf-8-sig").replace("\r\n", "\n")) for data in (original, packed)]
    checks["pack-same-attention-math-bridge"] = scripts[0] == scripts[1]
    checks["pack-reviewed-fragments"] = all(
        hashlib.sha256(json.dumps(v, sort_keys=True).encode()).hexdigest() in PINS["avatar"] for v in scripts)
    print("STATIC cold-native original=" + oh + " desktop-baked=" + ph)
    for name, ok in checks.items():
        print(("PASS " if ok else "ISSUE ") + name)
    print("STATIC no product launched, live_desktop=UNVERIFIED")
    return all(checks.values())


def recovery_parts():
    native = source("desktop/NativeDesktop.cs")
    interaction = source("desktop/NativeInteraction.cs")
    chrome = source("desktop/DesktopChrome.cs")
    menus = source("desktop/DesktopMenus.cs")
    visibility = source("desktop/DesktopVisibility.cs")
    mount = block(native, "async Task MountNative(")
    detach = block(native, "void NativeDetach(")
    if not (mount.index("BeginCardTransfer(fingerprint);") < mount.index("ReleaseNativeLayer(")
            < mount.index("fingerprint = id;") < mount.index("!Shell.Ready(")
            < mount.index("!Shell.Reveal(") < mount.index("StartInteraction();") < mount.index("CommitCardTransfer(id);")
            and "CloseInteraction(retainCard);" in block(native, "void ReleaseNativeLayer(")
            and "if (!Shell.Ready(target.Bounds, out raised, out reason)) { NativeDetach(reason); return; }" in mount
            and "ExpireMs = 1200" in visibility):
        raise ValueError("review mount ordering")
    return {
        "PARTIAL": between(visibility, "internal bool Partial", "\n"),
        "VALID": block(visibility, "bool ValidReservations()"),
        "FRESH": block(visibility, "bool Fresh"),
        "OBSTACLES": block(visibility, "internal Rectangle[] Obstacles()"),
        "FREE": block(visibility, "internal bool Free("),
        "INTERSECTS": block(visibility, "static bool Intersects("),
        "CONTAINS": block(visibility, "static bool Contains("),
        "INTERIOR": block(chrome, "internal static Rectangle Interior("),
        "GAP": block(chrome, "static Rectangle Gap("),
        "CHATSPACE": block(chrome, "static Rectangle ChatSpace("),
        "PICK": between(block(chrome, "void PlaceChrome("), "var obstacles=", "if(nativeChat!=null && nativeChat.Expanded)"),
        "DETACH": between(detach, "ReleaseNativeLayer(", "\n"),
        "RELEASE": between(mount, "BeginCardTransfer(fingerprint);", "selected = target;"),
        "SETID": between(mount, "fingerprint = id;", "\n"),
        "COMMIT": between(mount, "CommitCardTransfer(id);", "\n"),
        "TOGGLE": between(block(menus, "void ToggleChrome()"), "if(nativeChat!=null)", "\n"),
        "GATE": block(interaction, "if(!chromeVisible || composerCard.IsEmpty)"),
    }


def child(args, cwd, env, data=None):
    result = subprocess.run(args, cwd=cwd, env=env, input=data or b"", capture_output=True,
                            timeout=20, creationflags=subprocess.CREATE_NO_WINDOW)
    if result.returncode:
        # Do not echo process paths, generated code or user data.
        errors = re.findall(rb"\bCS[0-9]{4}\b", result.stdout + result.stderr)
        raise RuntimeError("child failed " + str(result.returncode) + " " + ",".join(e.decode() for e in errors[:5]))
    return result.stdout.decode("ascii").splitlines()


def test_host(parts, cwd, env, recovery=False):
    harness = source("quality-v1/chat/Probe.cs.in")
    if recovery:
        harness += "\n" + source("quality-v1/chat/Recovery.cs.in")
    for key, value in parts.items():
        marker = "/*" + key + "*/"
        if harness.count(marker) != 1:
            raise ValueError("harness mismatch")
        harness = harness.replace(marker, value)
    (cwd / "Probe.cs").write_text(harness, encoding="utf-8-sig")
    compiler = Path(env["SystemRoot"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    flags = ["/define:RECOVERY", "/main:Host", "/r:System.Core.dll"] if recovery else []
    child([compiler, "/nologo", "/noconfig", "/warn:0", *flags, "/r:System.dll", "/r:System.Drawing.dll",
           "/out:Probe.exe", "Probe.cs"], cwd, env)
    results = child([cwd / "Probe.exe"], cwd, env)
    if recovery:
        return results, []
    if len(results) != 4 or not results[-1].startswith("TRACE "):
        raise ValueError("missing signal trace")
    return results[:-1], results[-1][6:].split(",")


def test_mock(parts):
    from dataclasses import field
    scope = dict(field=field, Intent=dict, __name__=__name__)
    for key in ("phrases", "intent", "mock"):
        exec(parts[key], scope)
    brain = scope["MockBrain"]()
    checks = [("你好", "wave"), ("こんにちは", "wave"), ("请举手", "raise_hand"),
              ("可以解释这个问题吗", "none")]
    for query, action in checks:
        response = brain.reply(query, [])
        try:
            response.send(None)  # synchronous mock only, no socket-capable event loop
        except StopIteration as done:
            item = done.value
        else:
            response.close()
            raise ValueError("unexpected async dependency")
        scope["validate_pair"](item.text, item.speech_ja)
        if (item.source != "mock" or item.action != action or item.payload()["state"] != "speaking"
                or item.intent["kind"] != "none"
                or (action == "none" and item.fallback != "offline_rule")):
            raise ValueError("mock contract changed")
    return "PASS mock: 4 bilingual cases, fixed actions and offline_rule"


def main():
    if set(sys.argv[1:]) - {"--fingerprint", "--strict", "--recovery", "--integration"}:
        raise ValueError("unexpected argument")
    if "--integration" in sys.argv:
        if set(sys.argv[1:]) - {"--integration", "--strict"}:
            raise ValueError("integration is a separate read-only check")
        ok = integrations()
        return int(not ok and "--strict" in sys.argv)
    recovery = "--recovery" in sys.argv
    parts = {"host": host_parts(), "recovery": recovery_parts()} if recovery else {
        "host": host_parts(), "mock": mock_parts(), "avatar": avatar_parts(),
        "routing": {"TAPACTOR": block(source("desktop/NativeInteraction.cs"), "void TapActor()")}}
    digests = {k: hashlib.sha256(json.dumps(v, sort_keys=True).encode()).hexdigest()
               for k, v in parts.items()}
    print("ISOLATED chat fragments", json.dumps(digests))
    if "--fingerprint" in sys.argv:
        return 0
    changed = [k for k, v in digests.items() if v not in PINS[k]]
    if changed:
        print("REVIEW unpinned fragments, execution skipped", ",".join(changed))
        return 2
    drift = not recovery and parts["avatar"]["attention"] != block(source("avatar/kurisu2d/attention.js"), "function makeAttention(")
    if drift:
        print("REVIEW source/bundle makeAttention mismatch, testing on-disk bundle only")
    with TemporaryDirectory(dir=HERE, prefix="synthetic-") as tmp:
        env = {k: os.environ[k] for k in ("SystemRoot", "ProgramFiles")}
        env.update(TEMP=tmp, TMP=tmp, HOME=tmp, USERPROFILE=tmp, LOCALAPPDATA=tmp)
        cwd = Path(tmp)
        results, trace = test_host(parts["host"] | parts["recovery" if recovery else "routing"], cwd, env, recovery)
        if not recovery:
            results.append(test_mock(parts["mock"]))
            payload = json.dumps(dict(parts["avatar"], trace=trace)).encode("ascii")
            node = Path(env["ProgramFiles"]) / "nodejs/node.exe"
            results.extend(child([node, HERE / "feedback.cjs"], cwd, env, payload))
    for line in results:
        print(line)
    if len(results) != (5 if recovery else 6) or any(not s.startswith(("PASS ", "ISSUE ")) for s in results):
        raise ValueError("incomplete probe")
    issues = sum(s.startswith("ISSUE ") for s in results)
    bundle = "SKIPPED" if recovery else str(drift)
    print("ISOLATED issues=" + str(issues) + " bundleDrift=" + bundle + " live_desktop=UNVERIFIED")
    return int("--strict" in sys.argv and (issues > 0 or drift))


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as error:
        print("REVIEW incomplete probe", type(error).__name__,
              str(error) if isinstance(error, RuntimeError) else "")
        raise SystemExit(2)
