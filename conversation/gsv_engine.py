"""Private GPT-SoVITS V5 Turbo adapter. Construct once in a dedicated offline worker.

Importing this module does not load CUDA, the reference clip or model assets.
Construction sets process-wide import paths, caches and an irreversible network
guard. The host owns process lifetime, segmentation, transport and playback.
"""
from __future__ import annotations

import gc
import hashlib
import importlib.util
import json
import logging
import os
import sys
import tempfile
import threading
import time
import types
from contextlib import contextmanager, redirect_stderr, redirect_stdout
from pathlib import Path

_DATA = Path(__file__).resolve().parent / "voice_data"
_ROOT = _DATA / "ab" / "gsv"
_CODE = _ROOT / "GPT-SoVITS-6d51ffceafbf240145619af4c92408a6e54b7924"
_GSV = _CODE / "GPT_SoVITS"
_WEIGHTS = _GSV / "pretrained_models"
_RUNTIME = _DATA / "gsv_runtime"
_DIALOGUE = _DATA / "episode_review" / "dialogue"
_ID = "05_0758160_0763500"
_CLIP = _DIALOGUE / "clips" / f"sg{_ID}.wav"
_LANGUAGES = {"ja-JP": "all_ja", "zh-CN": "all_zh"}
_SEED = 2026
_LOCK = threading.Lock()
# Chat and preloading always use regular. The repair tools can request a
# selected Mandarin take. All variants retain the same reference and weights.
_SAMPLING = {
    "regular": (15, 1.0),
    "steady": (8, 0.92),
    "precise": (5, 0.88),
    "broad": (20, 0.96),
}


def _spoken_text(line: str, locale: str) -> str:
    # The installed Japanese dictionary splits the given name into the
    # readings for 紅, 莉 and 栖. Supply its pronunciation only to the frontend.
    # Cache IDs, subtitle strings, validation and the reference stay unchanged.
    return line.replace("紅莉栖", "クリス") if locale == "ja-JP" else line

# lj1995/GPT-SoVITS (MIT), revision 8f8857563c040d542de108a2c18b0425abd6c9c5.
# Upstream deserializes pickle-based weights. Pin actual bytes before importing it.
_SHA256 = {
    "s1v3.ckpt": "87133414860ea14ff6620c483a3db5ed07b44be42e2c3fcdad65523a729a745a",
    "gsv-v5-pretrained/s2Gv5turbo.pth": "287b32a06b7d486f5303ec520468b0728fb01aac8b0f5d86fd5455c9a1d3e022",
    "gsv-v5-pretrained/vocoder.pth": "b7543c83222aa2105bb4efb56845086bc5f2eeba61243d723ffa062052b3221f",
    "chinese-hubert-base/pytorch_model.bin": "24164f129c66499d1346e2aa55f183250c223161ec2770c0da3d3b08cf432d3c",
    "chinese-hubert-base/config.json": "c3e5060a1277e0f078cc6be9da4528a605dba6ece93018981fe2c820e5c7b103",
    "chinese-hubert-base/preprocessor_config.json": "dcd684124d06722947939d41ea6ae58dbf10968c60a11a29f23ddc602c64a29b",
    "chinese-roberta-wwm-ext-large/pytorch_model.bin": "e53a693acc59ace251d143d068096ae0d7b79e4b1b503fa84c9dcf576448c1d8",
    "chinese-roberta-wwm-ext-large/config.json": "3d57de2fd7e80d0e5c8ff194f0bbb6baa10df7e43fc262a0cc71298a78b0a3e5",
    "chinese-roberta-wwm-ext-large/tokenizer.json": "173796956820ea27bd14f76bf28162607ff4254807e2948253eb5b46f5bb643b",
}


def _checked(path: Path) -> Path:
    if path.resolve(strict=True) != path:
        raise ValueError("unexpected private path")
    return path


def _verify(path: Path, expected: str) -> None:
    digest = hashlib.sha256()
    with _checked(path).open("rb") as source:
        for block in iter(lambda: source.read(2**20), b""):
            digest.update(block)
    if digest.hexdigest() != expected:
        raise ValueError("asset verification failed")


def _reference() -> str:
    manifest = _checked(_DIALOGUE / "candidates.json")
    rows = json.loads(manifest.read_bytes())
    row, = (r for r in rows if r.get("id") == _ID)
    text = row["transcript_ja"]
    if (row["audio"] != _CLIP.relative_to(_DIALOGUE).as_posix()
            or row["listening_review"] != "user_kept" or row["seconds"] != 5.34
            or hashlib.sha256(text.encode()).hexdigest() !=
            "e6c05ef7487ce3e3b9ca43a844a490d55e000a6d7dbe27a8a3e0a8b0e0a746cf"):
        raise ValueError("unexpected reference")
    _verify(_CLIP, "4a716d4d37219f8f6a0c2efba3d883c6a2131ae1608d9483c4c90420509f9923")
    return text


def _verify_installation() -> None:
    # Keep the audition's offline pypinyin path, inference interface and prepared
    # Open JTalk dictionary. Missing dictionaries cause upstream to write to source.
    _checked(_GSV / "configs")
    _verify(_GSV / "TTS_infer_pack/TTS.py", "1357148744371720a35619efd2a9303baed42901ec141dcaf04242632fe5c526")
    _verify(_GSV / "text/chinese2.py", "ce3cfbb104cbe147f3c9a0b633775208247e6b86d1336ab5c80fbb4bf745777b")
    dictionary = _GSV / "text/ja_userdic"
    _verify(dictionary / "user.dict", "b44817ce96e24be7bcfdd009d834b5237fe044dc9ed5f2f9709f71da9d506fed")
    _verify(dictionary / "userdict.csv", "d857e443ee48d9641096816a98996669602895411e4330d7d91d1dbe1103389f")
    _verify(dictionary / "userdict.md5", "77540a0350d4201a7e0d9359a5c30b667434dae9bc9e610bb9d9dd61ea4748a5")


def _verify_models():
    for name, digest in _SHA256.items():
        _verify(_WEIGHTS / name, digest)
    # Prevent Transformers from preferring an unverified alternate file.
    for folder in ("chinese-hubert-base", "chinese-roberta-wwm-ext-large"):
        if any(f"{folder}/{p.name}" not in _SHA256 for p in (_WEIGHTS / folder).iterdir()):
            raise ValueError("unexpected model assets")


def _offline(event, args):
    if event in {"socket.connect", "socket.bind", "socket.getaddrinfo",
                 "socket.sendto", "socket.sendmsg", "urllib.Request"}:
        raise PermissionError("offline speech worker")


def _configure_worker() -> None:
    sys.addaudithook(_offline)
    sys.dont_write_bytecode = True
    paths = (_ROOT / "patches", _ROOT / "deps", _ROOT / "extra", _ROOT / "ja_packages", _CODE, _GSV)
    sys.path[:0] = [str(_checked(p)) for p in paths]
    # The speech worker has no text generation/scoring pipeline. Avoid loading the
    # optional sklearn / dataframe stack when importing transformer encoders.
    os.environ.update(USE_TF="0", USE_FLAX="0")
    sys.modules.setdefault("sklearn", None)
    _RUNTIME.mkdir(exist_ok=True)
    temp = _checked(_RUNTIME) / "tmp"
    temp.mkdir(exist_ok=True)
    tempfile.tempdir = str(_checked(temp))
    os.environ.update(
        AMADEUS_INFERENCE_ONLY="1",
        HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1",
        HF_HUB_DISABLE_IMPLICIT_TOKEN="1", TOKENIZERS_PARALLELISM="false",
        HF_HOME=str(_RUNTIME / "hf"), TORCH_HOME=str(_RUNTIME / "torch"),
        NUMBA_CACHE_DIR=str(_RUNTIME / "numba"), CUDA_CACHE_PATH=str(_RUNTIME / "cuda"),
        MPLCONFIGDIR=str(_RUNTIME / "mpl"), XDG_CACHE_HOME=str(_RUNTIME),
        TMP=str(temp), TEMP=str(temp), PYTHONDONTWRITEBYTECODE="1",
        OMP_NUM_THREADS="3", MKL_NUM_THREADS="3", OPENBLAS_NUM_THREADS="2",
        PYTORCH_CUDA_ALLOC_CONF="expandable_segments:True", language="en_US",
        OPEN_JTALK_DICT_DIR=str(_checked(_ROOT / "deps/pyopenjtalk/dictionary")),
    )


_TOKEN_HASH = "8bd0362d060341c34aa99c6e7d75da84e730bb0eeb283f9b773e505f4b88af3c"


def _save_tokens(tensor):
    data = tensor.detach().cpu().numpy().astype("<i8").tobytes()
    if len(data) == 1184 and hashlib.sha256(data).hexdigest() == _TOKEN_HASH:
        try:
            with (_checked(_RUNTIME) / "reference-v1.bin").open("xb") as stream:
                stream.write(data)
        except (OSError, ValueError):
            pass


def _load_tokens():
    # Private, optional short token stream from the reviewed 5.34 s clip.
    # No user replies, filenames, pickle, or reusable model are stored here.
    try:
        path = _checked(_RUNTIME / "reference-v1.bin")
        with path.open("rb") as f:
            data = f.read(1185)
        if len(data) == 1184 and hashlib.sha256(data).hexdigest() == _TOKEN_HASH:
            return data
    except (OSError, ValueError):
        pass
    return None


def _check_cuda(cuda, *, compact: bool) -> None:
    # Only the checked reference avoids loading the auxiliary HuBERT
    # encoder. A long bilingual session then reserves about 2.4 GiB on
    # the target GPU. Keep more than a GiB of headroom for transients.
    reserve = 3.5 if compact else 4.5
    if not cuda.is_available() or cuda.mem_get_info()[0] <= reserve * 1024**3:
        raise RuntimeError("CUDA unavailable")


@contextmanager
def _v5_imports():
    """Defer the optional training and Chinese encoder stack in the pinned adapter."""
    import importlib
    import transformers
    def bind(module, name):
        def call(*args, **kwargs):
            return getattr(importlib.import_module(module), name)(*args, **kwargs)
        return call
    class LazyBert:
        @staticmethod
        def from_pretrained(*args, **kwargs):
            return transformers.AutoModelForMaskedLM.from_pretrained(*args, **kwargs)
    class LazyTokenizer:
        @staticmethod
        def from_pretrained(*args, **kwargs):
            return transformers.AutoTokenizer.from_pretrained(*args, **kwargs)
    def cached_mel(*args, **kwargs):
        if not args and kwargs == dict(sr=32000,n_fft=1280,n_mels=100,fmin=0,fmax=None):
            # Slaney filterbank for v5. Keep float32 rounding at each stage.
            import numpy as np
            log_step = np.log(6.4)/27
            mels = np.linspace(0.,15+np.log(16.)/log_step,102)
            hz = (200./3.)*mels
            hz[mels>=15] = 1000*np.exp(log_step*(mels[mels>=15]-15))
            ramps = hz[:,None]-np.fft.rfftfreq(1280,1./32000)
            steps = np.diff(hz)[:,None]
            weights=np.maximum(0,np.minimum(-ramps[:-2]/steps[:-1],ramps[2:]/steps[1:])).astype('float32')
            weights *= (2/(hz[2:]-hz[:-2]))[:,None]
            if hashlib.sha256(weights.tobytes()).hexdigest() == "a78b336d450afdef2fd15193a8d03faebc11fced4c183cdc65c1abe9e3e11b30":
                return weights
        return bind("librosa.filters", "mel")(*args,**kwargs)
    # The pinned v5 adapter uses chinese2 only. Optional older-version
    # training and super-resolution dependencies are imported on demand.
    packages = {
        "text.chinese": [], "feature_extractor.cnhubert": ["CNHubert"],
        "peft": ["LoraConfig", "get_peft_model"], "librosa.filters": ["mel"],
        "tools.audio_sr": ["AP_BWE"], "sv": ["SV"],
    }
    injected = {}
    try:
        for module,names in packages.items():
            if module not in sys.modules:
                lazy = types.ModuleType(module)
                lazy.__spec__ = importlib.machinery.ModuleSpec(module, None)
                for name in names:
                    setattr(lazy, name, cached_mel if module=='librosa.filters' else bind(module, name))
                sys.modules[module] = injected[module] = lazy
        for name, member in (("AutoModelForMaskedLM", LazyBert), ("AutoTokenizer", LazyTokenizer)):
            if name not in vars(transformers):
                setattr(transformers, name, member)
        yield
    finally:
        for module,lazy in injected.items():
            if sys.modules.get(module) is lazy:
                del sys.modules[module]
        for name,member in (("AutoModelForMaskedLM", LazyBert), ("AutoTokenizer", LazyTokenizer)):
            if vars(transformers).get(name) is member:
                delattr(transformers,name)


def _frontend() -> None:
    # The audition used fixed monolingual inputs and the local pure-Python jieba.
    class Monolingual:
        @staticmethod
        def getTexts(text, lang):
            if lang not in ("ja", "zh"):
                raise ValueError("unsupported language")
            return [{"text": text, "lang": lang}]

    segmenter = types.ModuleType("text.LangSegmenter")
    segmenter.LangSegmenter = Monolingual
    sys.modules[segmenter.__name__] = segmenter


def _jieba():
    if "jieba_fast.posseg" in sys.modules:
        return
    script = _checked(_ROOT / "env/Lib/site-packages/jieba/__init__.py")
    spec = importlib.util.spec_from_file_location("jieba", script)
    jieba = importlib.util.module_from_spec(spec)
    sys.modules["jieba"] = jieba
    spec.loader.exec_module(jieba)
    import jieba.posseg

    sys.modules["jieba_fast"] = jieba
    sys.modules["jieba_fast.posseg"] = jieba.posseg


@contextmanager
def _quiet():
    # Upstream prints the target, prompt, phonemes and tracebacks on both streams.
    with _LOCK, open(os.devnull, "w", encoding="utf-8") as sink:
        previous, level = Path.cwd(), logging.root.manager.disable
        with redirect_stdout(sink), redirect_stderr(sink):
            try:
                logging.disable(logging.CRITICAL)
                os.chdir(_checked(_CODE))
                yield
            finally:
                os.chdir(previous)
                logging.disable(level)


class GsvEngine:
    """A single resident model with one pinned reference. All calls serialize."""

    def __init__(self):
        try:
            with _quiet():
                self._prompt = _reference()
                _verify_installation()
                _configure_worker()
                self._load()
        except Exception:
            raise RuntimeError("gsv_initialization_failed") from None

    def _load(self):
        from concurrent.futures import ThreadPoolExecutor
        with ThreadPoolExecutor(max_workers=1) as pool:
            checked = pool.submit(_verify_models)
            import torch
            checked.result()
        import numpy as np

        if not hasattr(self, "_torch"):
            torch.set_num_threads(3)
            torch.set_num_interop_threads(1)
        tokens = _load_tokens()
        _check_cuda(torch.cuda, compact=tokens is not None)
        _frontend()
        with _v5_imports():
            from TTS_infer_pack.TTS import TTS, TTS_Config, set_seed, splits

        class ReadOnlyConfig(TTS_Config):
            def save_configs(self, configs_path=None):
                self.update_configs()  # upstream normally also writes tts_infer.yaml

        cfg = ReadOnlyConfig({"custom": {
            "version": "v5turbo", "device": "cuda", "is_half": True,
            "t2s_weights_path": str(_WEIGHTS / "s1v3.ckpt"),
            "vits_weights_path": str(_WEIGHTS / "gsv-v5-pretrained/s2Gv5turbo.pth"),
            "bert_base_path": str(_WEIGHTS / "chinese-roberta-wwm-ext-large"),
            "cnhuhbert_base_path": str(_WEIGHTS / "chinese-hubert-base"),
        }})
        class SessionTTS(TTS):
            # The standalone generator collects the entire Python heap and
            # releases the CUDA allocator after every segment. Reuse the arena
            # within a turn. The parent also retires the whole idle process.
            last_trim = 0.

            def init_cnhuhbert_weights(self, base_path):
                if tokens is None:
                    super().init_cnhuhbert_weights(base_path)

            def init_bert_weights(self, base_path):
                # Japanese uses zero BERT features. Load only for Chinese.
                self.bert_model = self.bert_tokenizer = None

            def chinese(self):
                if self.bert_model is None:
                    with torch.inference_mode(False), torch.no_grad():
                        _jieba()
                        super().init_bert_weights(self.configs.bert_base_path)
                    self.text_preprocessor.bert_model = self.bert_model
                    self.text_preprocessor.tokenizer = self.bert_tokenizer

            def empty_cache(self):
                now = time.monotonic()
                if now - self.last_trim > 30 or torch.cuda.memory_reserved() > 4 * 1024**3:
                    self.last_trim = now
                    super().empty_cache()

        model = SessionTTS(cfg)
        if model.configs.version != "v5turbo" or not model.configs.is_half:
            raise RuntimeError("wrong voice model")
        gc.collect()
        torch.cuda.empty_cache()
        # Populate the pinned version's existing prompt cache during warm-up.
        # Match TTS.run's TF32 policy and punctuation normalization exactly.
        with torch.inference_mode():
            set_seed(_SEED)
            if tokens is None:
                model.set_ref_audio(str(_CLIP))
                # Install the derived token stream only for the reviewed clip,
                # never an utterance. Missing or invalid caches are optional.
                _save_tokens(model.prompt_cache["prompt_semantic"])
            else:
                model.prompt_cache["prompt_semantic"] = torch.from_numpy(np.frombuffer(tokens,dtype="<i8").copy()).to("cuda")
                model._set_ref_spec(str(_CLIP))
                model._set_ref_audio_path(str(_CLIP))
            prompt = self._prompt.strip("\n")
            if prompt[-1] not in splits:
                prompt += "。"
            phones, bert, normalized = model.text_preprocessor.segment_and_extract_feature_for_text(
                prompt, "all_ja", model.configs.version
            )
            model.prompt_cache.update(
                prompt_text=prompt, prompt_lang="all_ja", phones=phones,
                bert_features=bert, norm_text=normalized,
            )
        self._model, self._torch, self._np = model, torch, np

    def prepare(self, locale):
        if locale == "zh-CN":
            with _quiet():
                self._model.chinese()

    def park(self, light=False):
        with _quiet():
            if light:
                self._model = None
            else:
                self._model.set_device("cpu", save=False)
            gc.collect()
            self._torch.cuda.empty_cache()
        # Offer inactive private pages back to Windows, only in our own worker.
        import ctypes
        if os.name == "nt":
            try:
                kernel = ctypes.WinDLL("kernel32")
                kernel.GetCurrentProcess.restype = ctypes.c_void_p
                kernel.K32EmptyWorkingSet(ctypes.c_void_p(kernel.GetCurrentProcess()))
            except (OSError, AttributeError):
                pass

    def resume(self):
        with _quiet():
            if self._model is None:
                self._prompt = _reference()
                _verify_installation()
                self._load()
            else:
                self._model.set_device("cuda", save=False)
            self._model.last_trim = time.monotonic()

    def synthesize(self, line: str, locale: str, *, seed: int = _SEED, profile: str = "regular") -> bytes:
        """Return headerless mono 48 kHz signed PCM16LE, never a silent error clip."""
        if not isinstance(locale, str) or locale not in _LANGUAGES:
            raise ValueError("unsupported_locale")
        if type(seed) is not int or not 0 <= seed < 2**31:
            raise ValueError("invalid_seed")
        if (type(profile) is not str or profile not in _SAMPLING
                or profile != "regular" and locale != "zh-CN"):
            raise ValueError("invalid_profile")
        if not isinstance(line, str) or not line.strip() or any(c in line for c in "\0\r\n"):
            raise ValueError("invalid_line")
        top_k, temperature = _SAMPLING[profile]
        params = dict(
            text=_spoken_text(line, locale), text_lang=_LANGUAGES[locale], prompt_text=self._prompt,
            prompt_lang="all_ja", ref_audio_path=str(_CLIP), seed=seed,
            top_k=top_k, top_p=1.0, temperature=temperature, text_split_method="cut0",
            batch_size=1, speed_factor=1.0, split_bucket=False, fragment_interval=0.15,
            use_cuda_graph=False, use_flash_attention=False, parallel_infer=True,
            streaming_mode=False, return_fragment=False, sample_steps=4,
        )
        try:
            with _quiet(), self._torch.inference_mode():
                if locale == "zh-CN":
                    self._model.chinese()
                (rate, audio), = self._model.run(params)
                if (rate != 48000 or audio.ndim != 1 or audio.dtype != self._np.int16
                        or not audio.size or not audio.any()):
                    raise ValueError("invalid speech output")
                return audio.astype("<i2", copy=False).tobytes()
        except Exception:
            raise RuntimeError("gsv_synthesis_failed") from None
