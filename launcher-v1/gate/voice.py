"""Offline inventory for the desktop's selected A voice. Python 3.11+.

Never import project code, model libraries or the worker. All model checks are
streaming digests. Never put a filename, transcript, environment value or raw
exception in a report. No model loading, synthesis, playback or downloads.
"""
from __future__ import annotations

import ast
import ctypes
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import struct
import warnings


PAYLOAD = ("conversation/gsv_worker.py", "conversation/gsv_engine.py",
           "conversation/gsv_cache.py", "conversation/fixed_lines.py")
REVISION = "6d51ffceafbf240145619af4c92408a6e54b7924"
MODEL_ROLES = ("语义模型", "声学模型", "声码器", "HuBERT 权重", "HuBERT 配置", "HuBERT 预处理配置",
               "RoBERTa 权重", "RoBERTa 配置", "RoBERTa 分词器")
# The reviewed adapter binds its profiles, prompts and model file digests to
# this revision. Read its literal table without running even the import code.
ADAPTERS = {
    "gsv_engine.py": "26d7c2a6888a54047b37ebf28fd2402ac9c4e76e998c3d25dbb01eae02c52261",
    "gsv_worker.py": "8016e5e01f97ccf227a746d3ec93720cfaf814ab77629aa97fe0c426f35457bd",
    "gsv_cache.py": "a5d4a4c76dd014f8180d05c3a5cc4e9814fc5c82609077b0651f6fee0a04307a",
}
FRONTENDS = {
    "TTS_infer_pack/TTS.py": "1357148744371720a35619efd2a9303baed42901ec141dcaf04242632fe5c526",
    "AR/models/t2s_lightning_module.py": "c88cd8c7bf3af74f4467e1f14e50d18d9eed819a07bffc950d9243e02f6a75dd",
    "module/models_v5.py": "0f53b51191473cf080798fc3df405e6c5a3f146c6c0d5298c3f951b013f03087",
    "text/chinese2.py": "ce3cfbb104cbe147f3c9a0b633775208247e6b86d1336ab5c80fbb4bf745777b",
    "text/japanese.py": "2b898d16ac912797d19d78c936f700ef31fa34b298f3e222f8d33a17faa610e2",
    "text/ja_userdic/user.dict": "b44817ce96e24be7bcfdd009d834b5237fe044dc9ed5f2f9709f71da9d506fed",
    "text/ja_userdic/userdict.csv": "d857e443ee48d9641096816a98996669602895411e4330d7d91d1dbe1103389f",
    "text/ja_userdic/userdict.md5": "77540a0350d4201a7e0d9359a5c30b667434dae9bc9e610bb9d9dd61ea4748a5",
}


def _require(value):
    if not value:
        raise ValueError


def _checked(path: Path, directory=False) -> Path:
    # Do not follow a symlink/junction before inspecting its parent chain.
    _require(path.is_absolute() and ".." not in path.parts)
    if os.name == "nt":
        _require(re.fullmatch(r"[A-Za-z]:", path.drive))
        _require(ctypes.windll.kernel32.GetDriveTypeW(path.anchor) in (2, 3, 6))
    for part in (*reversed(path.parents), path):
        info = part.lstat()
        _require(not stat.S_ISLNK(info.st_mode)
                 and not getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT)
        if part != path or directory:
            _require(stat.S_ISDIR(info.st_mode))
        else:
            _require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1 and info.st_size > 0)
    return path


def _text(path: Path):
    path = _checked(path)
    with path.open("rb") as stream:
        raw = stream.read(1024 * 1024 + 1)
    _require(len(raw) <= 1024 * 1024)
    return raw.decode("utf-8").replace("\r\n", "\n")


def _verify(path: Path, expected: str):
    with _checked(path).open("rb") as stream:
        _require(hashlib.file_digest(stream, "sha256").hexdigest() == expected)


def _files(base, names):
    for name in names.split():
        _checked(base / name)


def _assignments(source):
    # Avoid even warning text from malformed input reaching the release log.
    with warnings.catch_warnings():
        warnings.simplefilter("error")
        return {node.targets[0].id: node.value for node in ast.parse(source).body
                if isinstance(node, ast.Assign) and isinstance(node.targets[0], ast.Name)}


def _adapter(folder):
    for name, expected in ADAPTERS.items():
        source = _text(folder / name)
        _require(hashlib.sha256(source.encode()).hexdigest() == expected)
        if name == "gsv_engine.py":
            config = _assignments(source)
    _require(ast.literal_eval(config["_LANGUAGES"]) == {"ja-JP": "all_ja", "zh-CN": "all_zh"})
    weights = ast.literal_eval(config["_SHA256"])
    _require(len(weights) == len(MODEL_ROLES))
    return weights, ast.literal_eval(config["_ID"])


def _reference(data, key):
    # Only the single reference selected by the adapter. Never derive paths
    # from the private manifest, and don't retain its transcript in the report.
    directory = data / "episode_review/dialogue"
    rows = json.loads(_text(directory / "candidates.json"))
    row, = (item for item in rows if item.get("id") == key)
    clip = f"clips/sg{key}.wav"
    _require(row["audio"] == clip and row["listening_review"] == "user_kept" and row["seconds"] == 5.34)
    _require(hashlib.sha256(row["transcript_ja"].encode()).hexdigest() ==
             "e6c05ef7487ce3e3b9ca43a844a490d55e000a6d7dbe27a8a3e0a8b0e0a746cf")
    _verify(directory / clip, "4a716d4d37219f8f6a0c2efba3d883c6a2131ae1608d9483c4c90420509f9923")


def _model_layout(folder, weights):
    # Transformers can prefer an unverified alternate file. Mirror the engine.
    for name in ("chinese-hubert-base", "chinese-roberta-wwm-ext-large"):
        _require(all(f"{name}/{path.name}" in weights for path in _checked(folder / name, True).iterdir()))


def _frontend(base, code):
    gsv = code / "GPT_SoVITS"
    _checked(gsv / "configs", True)  # ReadOnlyConfig is supplied in memory, not from a YAML file.
    _verify(code / "tools/portable_runtime.py", "1f739c853946fdfbdc7b973ff4a76acceb6f6ad3f63e17ca80377d61a7377f9a")
    for name, digest in FRONTENDS.items():
        _verify(gsv / name, digest)
    _files(code, "tools/acceleration.py tools/i18n/locale/en_US.json tools/audio_sr.py")
    _files(gsv, """TTS_infer_pack/TextPreprocessor.py TTS_infer_pack/text_segmentation_method.py
        AR/models/t2s_model.py module/models.py BigVGAN/bigvgan.py feature_extractor/cnhubert.py
        process_ckpt.py sv.py text/opencpop-strict.txt text/tone_sandhi.py text/cleaner.py""")
    _files(base, """patches/packaging/__init__.py extra/resampy/__init__.py
        ja_packages/sudachipy/__init__.py ja_packages/sudachidict_core/resources/system.dic
        env/Lib/site-packages/jieba/__init__.py env/Lib/site-packages/jieba/dict.txt
        env/Lib/site-packages/jieba/posseg/__init__.py""")
    _files(base / "deps", """numpy/__init__.py numpy/core/_multiarray_umath.cp310-win_amd64.pyd
        pyopenjtalk/__init__.py pyopenjtalk/openjtalk.cp310-win_amd64.pyd
        pyopenjtalk/dictionary/char.bin pyopenjtalk/dictionary/matrix.bin
        pyopenjtalk/dictionary/sys.dic pyopenjtalk/dictionary/unk.dic
        pypinyin/__init__.py cn2an/__init__.py ffmpeg/__init__.py peft/__init__.py""")
    _versions(base / "deps", "numpy-1.26.4 pyopenjtalk_plus-0.4.1.post11 pypinyin-0.56.0 peft-0.17.1")


def _versions(lib, items):
    for item in items.split():
        version = item.split("-", 1)[1]
        with _checked(lib / (item + ".dist-info") / "METADATA").open("rb") as f:
            _require(b"Version: " + version.encode() in f.read(4096).splitlines())


def _runtime():
    # JapaneseSource.LaunchGsv uses this exact environment, independent of
    # both the chat service and the Python running this inventory.
    venv = Path(os.environ["USERPROFILE"]) / "vibevoice_env"
    cfg = dict(s.split(" = ", 1) for s in _text(venv / "pyvenv.cfg").splitlines() if " = " in s)
    _require(re.fullmatch(r"3\.10\.\d+", cfg["version"]))
    with _checked(venv / "Scripts/python.exe").open("rb") as f:
        _require(f.read(2) == b"MZ")
        f.seek(60)
        f.seek(int.from_bytes(f.read(4), "little"))
        _require(f.read(6) == b"PE\0\0\x64\x86")
    _files(Path(cfg["home"]), "python.exe python310.dll Lib/encodings/__init__.py")
    lib = venv / "Lib/site-packages"
    _versions(lib, "torch-2.6.0+cu124 torchaudio-2.6.0+cu124 transformers-4.51.3")
    _files(lib, """torch/_C.cp310-win_amd64.pyd torch/lib/c10_cuda.dll torch/lib/torch_cuda.dll
        torch/lib/cudart64_12.dll torch/lib/cudnn64_9.dll torch/lib/cublas64_12.dll
        torchaudio/lib/_torchaudio.pyd torchaudio/lib/libtorchaudio.pyd transformers/__init__.py
        _soundfile_data/libsndfile_x64.dll soundfile.py librosa/__init__.py yaml/__init__.py
        numba/__init__.py scipy/__init__.py""")
    return "Python " + cfg["version"] + " x64 / torch + torchaudio 2.6.0+cu124 / transformers 4.51.3"


def _gpu():
    # Query NVML only. Do not create a CUDA context or reserve any device RAM.
    nv = ctypes.WinDLL("nvml.dll", winmode=0x800)  # LOAD_LIBRARY_SEARCH_SYSTEM32
    _require(nv.nvmlInit_v2() == 0)
    try:
        device = ctypes.c_void_p()
        version = ctypes.c_int()
        name = ctypes.create_string_buffer(80)
        memory = (ctypes.c_ulonglong * 3)()  # nvmlMemory_t: total, free, used
        _require(nv.nvmlSystemGetCudaDriverVersion_v2(ctypes.byref(version)) == 0 and version.value >= 12040)
        _require(nv.nvmlSystemGetDriverVersion(name, len(name)) == 0 and re.fullmatch(rb"\d+(\.\d+)+", name.value))
        _require(nv.nvmlDeviceGetHandleByIndex_v2(0, ctypes.byref(device)) == 0)
        _require(nv.nvmlDeviceGetMemoryInfo(device, ctypes.byref(memory)) == 0)
        if memory[1] <= 9 * 2**29:  # GsvEngine._load requires strictly more than 4.5 GiB.
            raise MemoryError
        return name.value.decode("ascii") + f" / CUDA {version.value // 1000}.{version.value % 1000 // 10}"
    finally:
        nv.nvmlShutdown()


def _audio():
    _require(ctypes.WinDLL("winmm.dll", winmode=0x800).waveOutGetNumDevs() > 0)


def _phrases(folder):
    tables = _assignments(_text(folder / "fixed_lines.py"))
    _require(ast.literal_eval(tables["SPEECH_LANGUAGES"]) == ("ja-JP", "zh-CN"))
    entries = {}
    for table in ("PHRASES", "OFFLINE_PHRASES"):
        for key, value in zip(tables[table].keys, tables[table].values, strict=True):
            name = ast.literal_eval(key)
            _require(re.fullmatch(r"[a-z_.]+", name) and name not in entries and value.func.id == "Phrase")
            entries[name] = (ast.literal_eval(value.args[0]), ast.literal_eval(value.args[1]))
    _require(entries and len(set(x[0] for x in entries.values())) == len(entries)
             and len(set(x[1] for x in entries.values())) == len(entries))
    return entries


def _cache(folder, entries, locale):
    # Optional accelerator. Compare metadata and hash PCM in chunks without
    # constructing WAVs, requesting synthesis or copying any audio elsewhere.
    version = "gsv-v5turbo-v1"
    for key, lines in entries.items():
        path = _checked(folder / ".voice_cache" / version / f"{key}.{locale}.wav")
        with path.open("rb") as f:
            size = path.stat().st_size
            header = struct.unpack("<4sI4s4sIHHIIHH4sI", f.read(44))
            left = header[-1]
            _require(header[:-1] == (b"RIFF", size - 8, b"WAVE", b"fmt ", 16, 1, 1, 48000, 96000, 2, 16, b"data"))
            _require(0 < left <= 1440000 and left % 2 == 0 and size <= 1444096)
            digest = hashlib.sha256()
            while left:
                block = f.read(min(65536, left))
                _require(block)
                digest.update(block)
                left -= len(block)
            meta = {"id": key, "text": lines[locale == "ja-JP"], "locale": locale,
                    "model": version, "sha256": digest.hexdigest()}
            raw = json.dumps(meta, sort_keys=True, ensure_ascii=False, separators=(",", ":")).encode()
            _require(f.read(4097) == struct.pack("<4sI", b"amds", len(raw)) + raw + bytes(len(raw) % 2))
    return f"{version} / {len(entries)}"


def inspect_voice(root: Path) -> dict:
    """Validate the actual runtime root. A copied worker cannot borrow assets from another tree."""
    resources, errors = [], []

    def check(role, operation, *, optional=False, version=None, digest=None):
        row = {"role": role, "required": not optional, "ok": False}
        resources.append(row)
        try:
            value = operation()
            if version or isinstance(value, str):
                row["version"] = version or value
            if digest:
                row["sha256"] = digest
            row["ok"] = True
            return value
        except Exception as exc:
            if not optional:
                reason = ("文件或目录缺失" if isinstance(exc, FileNotFoundError) else
                          "当前空闲显存未超过 4.5 GiB" if isinstance(exc, MemoryError) else
                          "版本、完整性或可用性检查未通过")
                errors.append(f"{role}，{reason}")
            return None

    folder = Path(root).absolute() / "conversation"
    data = folder / "voice_data"
    base = data / "ab/gsv"
    code = base / ("GPT-SoVITS-" + REVISION)
    adapter = check("A 语音工作进程与引擎", lambda: _adapter(folder), version="V5 Turbo / ja-JP + zh-CN")
    if adapter:
        weights, key = adapter
        models = code / "GPT_SoVITS/pretrained_models"
        for role, (name, digest) in zip(MODEL_ROLES, weights.items(), strict=True):
            check(role, lambda: _verify(models / name, digest), digest=digest)
        check("模型目录无未核验的替代文件", lambda: _model_layout(models, weights))
        check("本机日语参考音源及审核记录", lambda: _reference(data, key), version="ja-JP")
    check("推理组件、普通话分词与日语词典", lambda: _frontend(base, code), version=REVISION)
    check("A 语音专用解释器与运行库", _runtime)
    check("NVIDIA 驱动与显存", _gpu)
    check("WinMM 音频输出设备", _audio)
    entries = check("双语短句表", lambda: _phrases(folder))
    if entries:
        for locale in ("zh-CN", "ja-JP"):
            check(f"固定短句缓存 {locale}", lambda: _cache(folder, entries, locale), optional=True)
    return {"ok": not errors, "errors": errors, "resources": resources, "payload": list(PAYLOAD)}


if __name__ == "__main__":
    report = inspect_voice(Path(__file__).absolute().parents[2])
    print(json.dumps(report, ensure_ascii=True))
    raise SystemExit(0 if report["ok"] else 1)
