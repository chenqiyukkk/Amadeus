"""Regenerate the static, offline listening page using the checked-in fixed line IDs.
No model, microphone, speech output, personal texts or external resources are used.
"""
import argparse
from array import array
import collections
import json
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parents[1] / "conversation"))
import companion_cache as bank

ACTIONS = {
    "wave":"挥手", "nod":"点头", "wink":"眨单眼", "raise_hand":"举手", "explain":"摊掌讲解",
    "ponder":"托腮思考", "shake_head":"摇头", "shrug":"耸肩", "hands_on_hips":"叉腰",
    "cheer":"加油", "bow":"鞠躬", "salute":"敬礼", "peace":"比耶", "thumbs_up":"点赞",
    "heart":"双手比心", "clap":"鼓掌", "high_five":"击掌", "shush":"嘘", "facepalm":"扶额",
    "cross_arms":"抱臂", "stretch":"伸懒腰", "yawn":"打哈欠", "rub_eye":"揉眼睛",
    "fix_hair":"整理刘海", "adjust_tie":"整理领带", "check_time":"看手腕", "look_left":"向左看",
    "look_right":"向右看", "listen":"侧耳倾听", "tilt_head":"歪头", "point_left":"指左边",
    "point_right":"指右边", "point_up":"指上方", "point_down":"指下方", "idea":"灵光一闪",
    "beckon":"招手过来", "stop_palm":"示意停下", "present":"双手展示", "apologize":"双手合十",
    "surprised":"吓一跳", "laugh":"掩嘴笑", "blush":"捂脸害羞", "sigh":"叹气",
    "victory":"双臂欢呼", "balance":"张臂平衡", "dance":"轻快舞步", "spin":"转一圈", "welcome":"欢迎", "farewell":"挥手道别",
}
RESPONSES = {
    "stroll-left":"向左走", "stroll-right":"向右走", "stroll":"散步", "repeat":"再来一次",
    "classic":"常服", "lab":"白大褂", "in_order":"连续动作", "all":"全部动作",
    "stop_walk":"停止走动", "stop_sequence":"停止连续动作", "stop":"暂停动作", "moving":"正在走动",
    "blocked":"空间不足", "reduced":"减少动画", "orbit":"环绕模式", "unavailable":"暂时无法走动",
    "not_ready":"桌面未就绪", "interrupted":"动作中断", "language_ja":"切换日语",
    "demo_started":"文件动作演示", "demo_unavailable":"演示未就绪", "loading":"动作加载中", "legacy":"基础画面",
    "language_zh":"切换普通话", "language_pending":"等待提案确认", "language_failed":"语言未切换",
}
DROP = {
    "received":"选择操作", "cancelled":"已取消", "recycled":"已核实回收", "accepted":"系统已接受",
    "failed":"结果未核实", "recycling":"请求回收", "opening":"请求打开", "requestingadmin":"请求管理员权限",
    "locating":"请求定位", "openaccepted":"已接受打开请求", "adminaccepted":"已接受管理员请求",
    "locateaccepted":"已接受定位请求", "openuncertain":"打开结果未核实",
    "adminuncertain":"管理员运行结果未核实", "locateuncertain":"定位结果未核实",
}
DAY = {"morning":"早晨", "lunch":"午间", "afternoon":"午后", "evening":"傍晚", "night":"夜间",
       "goodnight":"晚安", "intro":"首次悬停", "hoverlines":"悬停", "lines":"待机"}
SECTIONS = ("待机与悬停","原地动作","走动与反馈","文件拖放","固定答复")


def waveform(data):
    # Downsample the display only. The player always reads the original PCM.
    samples = array("h", data)
    if sys.byteorder != "little":
        samples.byteswap()
    stride = max(1, len(samples) // 72)
    values = [max(map(abs, samples[i:i + stride:16]), default=0)
              for i in range(0, len(samples), stride)][:72]
    peak = max(values)
    if not peak:
        raise ValueError("silent clip")
    return [round(len(samples) / 48000, 3), [round((v / peak)**0.7 * 99) for v in values]]


def collect():
    catalog = collections.OrderedDict()
    for kind,key,zh,ja in bank.ROWS:
        short = key.rsplit(".",1)[-1]
        tags, number = [], None
        if kind == "Aside":
            tags.append(0)
            part = key.split(".")[1] if key.startswith("companion.") else short
            label = DAY.get(part, "待机")
            if key.startswith("companion.touch."):
                label = {"hair":"头发","face":"面部","sleeve":"衣袖","hand":"手边","feet":"腿部","stroll":"闲时走动"}[key.split(".")[2]]
            if key == "companion.hoverlines.08":
                label = "点击与悬停"
        if kind == "Gesture" or key in bank.SHARED_GESTURES:
            if short in ACTIONS:
                tags.append(1)
                label = ACTIONS[short]
                number = list(ACTIONS).index(short)+1
            else:
                tags.append(2)
                label = RESPONSES[short]
        if kind == "Drop":
            tags.append(3)
            label = DROP[short]
        catalog[key] = [zh, ja, label, tags, number]
    for key,line in bank.cache.PHRASES.items():
        record = catalog.setdefault(key,[line.zh, line.ja, "固定答复", [], None])
        assert record[:2] == [line.zh, line.ja]
        record[3].append(4)

    output = []
    for key,(zh,ja,label,tags,number) in catalog.items():
        audio = []
        for text,locale in ((zh,"zh-CN"),(ja,"ja-JP")):
            ids = bank.INDEX if key.startswith("companion.") else bank.cache._LINES
            assert ids[text,locale] == key
            data = bank.cache._read(text,locale,catalog=ids)
            if data is None:
                raise RuntimeError(f"Missing or damaged recording {key} {locale}")
            audio.append(waveform(data))
        output.append(dict(id=key, zh=zh, ja=ja, name=label, groups=tags, n=number, pcm=audio))
    counts = [sum(i in r["groups"] for r in output) for i in range(len(SECTIONS))]
    assert counts == [128,49,26,15,32] and len(output)==237
    print(dict(zip(SECTIONS, counts)), len(output)*2, "unique recordings")
    return {"version":bank.cache.VERSION,"groups":SECTIONS,"records":output}


def main():
    ap = argparse.ArgumentParser(allow_abbrev=False)
    ap.add_argument("--write", action="store_true", help="Update the embedded local index")
    options = ap.parse_args()
    file = HERE / "listen.html"
    text = file.read_text(encoding="utf-8")
    start = '<script id="catalog" type="application/json">'
    head,data = text.split(start,1)
    _,tail = data.split("</script>",1)
    serial = json.dumps(collect(), ensure_ascii=False, separators=(",",":")).replace("<", "\\u003c")
    updated = head+start+serial+"</script>"+tail
    if text != updated:
        if not options.write:
            raise SystemExit("The page needs rebuilding. Run this script with --write.")
        file.write_text(updated,encoding="utf-8",newline="\n")
    print("PASS listen.html — fixed recordings only")


if __name__ == "__main__":
    main()
