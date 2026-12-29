"""Offline bilingual companion lines. This catalog never receives user text."""
from pathlib import Path
from collections import Counter
import argparse
import json
import re
import sys
import time

if __package__:
    from . import gsv_cache as cache
else:
    import gsv_cache as cache

def load_catalog():
    rows = []
    ids = set()
    catalog = {}
    for row in Path(__file__).with_name("companion_lines.tsv").read_text(encoding="utf-8-sig").splitlines():
        group, key, zh, ja = row.split("\t")
        if (group not in ("Aside", "Drop", "Gesture") or key in ids
                or not re.fullmatch(r"[a-z][a-z0-9_-]*(?:\.[a-z0-9_-]+)*", key)
                or not re.search("[一-鿿]", zh) or not re.search("[ぁ-ゖァ-ヺ]", ja)):
            raise ValueError("invalid companion catalog")
        ids.add(key)
        for line, lang in ((ja, "ja-JP"), (zh, "zh-CN")):
            if ((line, lang) in catalog or len(line)>100 or '"' in line or "\\" in line
                    or line.strip()!=line or not line.isprintable()):
                raise ValueError("invalid phrase")
            if not key.startswith("companion.") and cache._LINES.get((line, lang)) != key:
                raise ValueError("unrecognized shared phrase")
            if key.startswith("companion.") and key in cache.PHRASES:
                raise ValueError("duplicate phrase ID")
            catalog[line, lang] = key
        rows.append((group, key, zh, ja))
    return rows, catalog

ROWS, INDEX = load_catalog()
# The three original demo lines are also asides. Reuse the same recording
# bytes for both triggers and keep every (language, phrase) unique in INDEX.
SHARED_GESTURES = frozenset(("wave", "nod", "raise_hand"))

def phrases(kind):
    for group, key, zh, ja in ROWS:
        if group == kind or kind == "Gesture" and group == "Aside" and key in SHARED_GESTURES:
            yield key, zh, ja

def source():
    """Produce only the static allowlists compiled into the native player."""
    blocks = []
    for kind in ("Aside", "Drop", "Gesture"):
        cases = "".join(f'                case "{zh}":id="{key}";ja="{ja}";break;\n'
                        for key, zh, ja in phrases(kind))
        if kind == "Gesture":
            # Share the very same text lookup with the native bilingual chat.
            # Captions work with disabled audio and never touch the filesystem.
            blocks.append("""        static string FindGesture(string text,out string ja)
        {
            string id;
            switch(text) {
%s                default:ja=null;return null;
            }
            return id;
        }
        internal static string GestureCaption(string text)
        {
            string ja;
            FindGesture(text,out ja);
            return ja;
        }
        internal static JapaneseSource CachedGesture(string text,string locale)
        {
            if(locale!="ja-JP" && locale!="zh-CN")return null;
            string ja;
            string id=FindGesture(text,out ja);
            return id==null?null:FixedRecording(id,locale,locale=="zh-CN"?text:ja);
        }
""" % cases)
            continue
        blocks.append("""        internal static JapaneseSource Cached%s(string text,string locale)
        {
            if(locale!="ja-JP" && locale!="zh-CN")return null;
            string id,ja;
            switch(text) {
%s                default:return null;
            }
            return FixedRecording(id,locale,locale=="zh-CN"?text:ja);
        }
""" % (kind, cases))
    return "".join(blocks)

def check_or_build(build=False):
    absent = [(line, lang) for line, lang in INDEX if cache._read(line, lang, catalog=INDEX) is None]
    n = 0
    start = time.monotonic()
    if build and absent:
        cache._folder(create=True)
        engine = cache._engine()
        for i,(line,lang) in enumerate(absent):
            try:
                pcm = cache._render_fixed(engine, line, lang, catalog=INDEX)
                if not 38400<=len(pcm)<=cache.MAX_PCM or not any(pcm):
                    raise ValueError("invalid audio duration or silence")
                cache._write(line, lang, pcm, catalog=INDEX)
                if cache._read(line, lang, catalog=INDEX)!=pcm:
                    raise ValueError("cache readback failed")
                n+=1
            except (RuntimeError, OSError, ValueError) as error:
                print("failed", INDEX[line,lang], lang, type(error).__name__, flush=True)
            if i==0 or (i+1)%10==0:
                print("ready",n,"/",len(absent),round(time.monotonic()-start,1),"s",file=sys.stderr,flush=True)
    return {"model":cache.VERSION,"groups":dict(Counter(r[0] for r in ROWS)),
            "ready":len(INDEX)-len(absent)+n,"missing":len(absent)-n,"built":n}

def main():
    p=argparse.ArgumentParser(allow_abbrev=False)
    m=p.add_mutually_exclusive_group()
    m.add_argument("--check",action="store_true")
    m.add_argument("--build",action="store_true")
    m.add_argument("--emit-csharp",action="store_true")
    a=p.parse_args()
    if a.emit_csharp:
        sys.stdout.write(source())
        return 0
    stats=check_or_build(a.build)
    print(json.dumps(stats))
    return bool(stats["missing"])

if __name__=="__main__":
    raise SystemExit(main())
